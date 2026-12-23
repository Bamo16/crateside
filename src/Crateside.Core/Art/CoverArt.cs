using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text;
using Crateside.Core.MusicBrainz;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Core.Art;

public enum CoverSize
{
    /// <summary>Centre-cropped to a square, 160 px a side, for lists.</summary>
    Small,

    /// <summary>The picture as embedded, unscaled.</summary>
    Full,
}

/// <summary>A cover picture on disk; <see cref="ETag"/> changes whenever the picture would.</summary>
public sealed record CoverImage(string Path, string ContentType, string ETag);

/// <summary>
/// Takes the picture attached to a track's audio file with ffmpeg and keeps it under
/// <see cref="CratesidePaths.ArtFolder"/> until the file it came from changes (#159).
/// </summary>
public sealed class CoverArt(
    IProcessRunner runner,
    CratesidePaths paths,
    ReleaseFillStore? fills = null,
    IUploadPicture? uploads = null
) : IDisposable
{
    private const int SmallSide = 160;
    private const string FileName = "ffmpeg";
    private const string HasArt = "art:";
    private const string HasNone = "none:";

    // Not "none:", so a track stamped before the upload's picture was asked for is looked at again.
    private const string HasNowhere = "nowhere:";

    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _running = new(3);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _tracks = new(
        StringComparer.Ordinal
    );

    private readonly SemaphoreSlim _asking = new(2);
    private readonly ConcurrentDictionary<string, long> _unanswered = new(StringComparer.Ordinal);

    /// <summary>
    /// The cover of <paramref name="trackKey"/> from the first of <paramref name="audioPaths"/> that
    /// carries a roughly square one, extracted on the first call; null when none does or ffmpeg cannot
    /// be run. A MusicBrainz cover fills in where no file carries a square picture, and a file's
    /// non-square picture (a video thumbnail) only shows where there is no MusicBrainz cover (ADR 0118).
    /// A track with neither gets its upload's own picture (ADR 0130).
    /// </summary>
    public async Task<CoverImage?> FindAsync(
        string trackKey,
        IEnumerable<string> audioPaths,
        CoverSize size,
        CancellationToken ct
    )
    {
        var files = audioPaths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => new FileInfo(path))
            .Where(file => file.Exists)
            .ToList();

        if (FilledCover(trackKey) is { } filled)
            files = [.. files, filled];

        var name = FileNameOf(trackKey);

        if (UploadFile(name) is { Exists: true } upload)
            files = [.. files, upload];

        var turn = _tracks.GetOrAdd(name, _ => new SemaphoreSlim(1, 1));

        await turn.WaitAsync(ct);

        try
        {
            if (!IsKept(name, files) && !await ExtractAsync(trackKey, name, files, ct))
                return null;

            return Read(name, size);
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>Drops the kept cover, so the next look extracts it from the audio then in use.</summary>
    public void Forget(string trackKey)
    {
        var name = FileNameOf(trackKey);

        foreach (var kind in new[] { "small.jpg", "full", "stamp", "checked" })
            try
            {
                File.Delete(Kept(name, kind));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still being read; the stamp no longer matches the new audio, which re-extracts.
            }
    }

    private FileInfo? FilledCover(string trackKey) =>
        fills?.Of(trackKey) is { CoverFile: { } fileName }
        && new FileInfo(Path.Combine(paths.CoversFolder, fileName)) is { Exists: true } file
            ? file
            : null;

    private bool IsKept(string name, List<FileInfo> files) =>
        ReadStamp(name) switch
        {
            null => false,
            var stamp when stamp.StartsWith(HasArt, StringComparison.Ordinal) => files.Count is 0
                || (
                    files.Any(file => HasArt + StampOf(file) == stamp)
                    && ReadChecked(name) == NoneStamp(files)
                ),
            var stamp => stamp == NowhereStamp(files),
        };

    /// <summary>False when ffmpeg could not be run, which keeps nothing so the next request tries again.</summary>
    private async Task<bool> ExtractAsync(
        string trackKey,
        string name,
        List<FileInfo> files,
        CancellationToken ct
    )
    {
        Directory.CreateDirectory(paths.ArtFolder);

        await _running.WaitAsync(ct);

        try
        {
            FileInfo? thumbnail = null;

            foreach (var file in files)
            {
                var taken = await TakeAsync(file, name, ct);

                if (taken is null)
                    return false;

                if (taken is not true)
                    continue;

                if (ImageSize.IsRoughlySquare(Temp(name, "full")))
                {
                    Keep(name, file, files);

                    return true;
                }

                thumbnail ??= file;
            }

            if (thumbnail is not null)
            {
                if (await TakeAsync(thumbnail, name, ct) is not true)
                    return false;

                Keep(name, thumbnail, files);

                return true;
            }

            var upload = UploadFile(name);
            var asked = upload.Exists ? false : await AskAsync(trackKey, upload.FullName, ct);

            if (asked is true)
            {
                upload.Refresh();

                if (await TakeAsync(upload, name, ct) is true)
                {
                    Keep(name, upload, [.. files, upload]);

                    return true;
                }
            }

            File.Delete(Kept(name, "small.jpg"));
            File.Delete(Kept(name, "full"));

            // No answer about the upload: keep nothing, so a later request asks again.
            if (asked is null)
                File.Delete(Kept(name, "stamp"));
            else
                File.WriteAllText(Kept(name, "stamp"), NowhereStamp(files));

            return true;
        }
        finally
        {
            File.Delete(Temp(name, "small.jpg"));
            File.Delete(Temp(name, "full"));
            _running.Release();
        }
    }

    /// <summary>Whether the upload's picture was saved; false when there is none to have, null when nobody could say.</summary>
    private async Task<bool?> AskAsync(string trackKey, string path, CancellationToken ct)
    {
        if (uploads is null)
            return false;

        if (
            _unanswered.TryGetValue(trackKey, out var since)
            && Environment.TickCount64 - since < AskAgainAfter.TotalMilliseconds
        )
            return null;

        await _asking.WaitAsync(ct);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var saved = await uploads.SaveAsync(trackKey, path, ct);

            if (saved is null)
                _unanswered[trackKey] = Environment.TickCount64;

            return saved;
        }
        finally
        {
            _asking.Release();
        }
    }

    private FileInfo UploadFile(string name) =>
        // No picture extension: ffmpeg then reads the format from the bytes (jpg or webp).
        new(Path.Combine(paths.CoversFolder, $"{name}.upload"));

    /// <summary>Extracts the file's picture to the temporary files; null when ffmpeg cannot be run.</summary>
    private async Task<bool?> TakeAsync(FileInfo file, string name, CancellationToken ct)
    {
        var small = await RunAsync(SmallArguments(file, Temp(name, "small.jpg")), ct);

        return small is true ? await RunAsync(FullArguments(file, Temp(name, "full")), ct) : small;
    }

    private void Keep(string name, FileInfo file, List<FileInfo> files)
    {
        File.Move(Temp(name, "small.jpg"), Kept(name, "small.jpg"), overwrite: true);
        File.Move(Temp(name, "full"), Kept(name, "full"), overwrite: true);
        File.WriteAllText(Kept(name, "checked"), NoneStamp(files));
        File.WriteAllText(Kept(name, "stamp"), HasArt + StampOf(file));
    }

    /// <summary>Whether ffmpeg wrote a picture; null when ffmpeg cannot be run.</summary>
    private async Task<bool?> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(RunLimit);

        try
        {
            var outcome = await runner.RunAsync(
                new ProcessRequest(FileName, arguments),
                limit.Token
            );

            return outcome.Succeeded;
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    private static string[] SmallArguments(FileInfo file, string output) =>
        [
            .. Input(file),
            "-vf",
            $"crop='min(iw,ih)':'min(iw,ih)',scale={SmallSide}:{SmallSide}",
            "-c:v",
            "mjpeg",
            "-q:v",
            "3",
            .. Output(output),
        ];

    private static string[] FullArguments(FileInfo file, string output) =>
        [.. Input(file), "-c:v", "copy", .. Output(output)];

    private static string[] Input(FileInfo file) =>
        ["-hide_banner", "-loglevel", "error", "-y", "-i", file.FullName, "-an", "-map", "0:v:0"];

    private static string[] Output(string path) =>
        ["-frames:v", "1", "-f", "image2", "-update", "1", path];

    private CoverImage? Read(string name, CoverSize size)
    {
        var path = Kept(name, size is CoverSize.Small ? "small.jpg" : "full");

        return
            File.Exists(path)
            && ReadStamp(name) is { } stamp
            && stamp.StartsWith(HasArt, StringComparison.Ordinal)
            ? new CoverImage(
                path,
                ContentTypeOf(path),
                $"{stamp[HasArt.Length..].Replace(':', '-')}-{size.ToString().ToLowerInvariant()}"
            )
            : null;
    }

    private static string ContentTypeOf(string path)
    {
        Span<byte> head = stackalloc byte[12];

        using var stream = File.OpenRead(path);
        var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);

        return head[..read] switch
        {
            [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
            [
                (byte)'R',
                (byte)'I',
                (byte)'F',
                (byte)'F',
                _,
                _,
                _,
                _,
                (byte)'W',
                (byte)'E',
                (byte)'B',
                (byte)'P',
            ] => "image/webp",
            _ => "image/jpeg",
        };
    }

    private string? ReadStamp(string name) =>
        File.Exists(Kept(name, "stamp")) ? File.ReadAllText(Kept(name, "stamp")) : null;

    /// <summary>The files looked at when the kept cover was chosen; a different list looks again.</summary>
    private string? ReadChecked(string name) =>
        File.Exists(Kept(name, "checked")) ? File.ReadAllText(Kept(name, "checked")) : null;

    private static string StampOf(FileInfo file) => $"{file.Length}:{file.LastWriteTimeUtc.Ticks}";

    private static string NoneStamp(List<FileInfo> files) =>
        HasNone + string.Join(';', files.Select(StampOf));

    private static string NowhereStamp(List<FileInfo> files) =>
        HasNowhere + string.Join(';', files.Select(StampOf));

    private string Kept(string name, string kind) =>
        Path.Combine(paths.ArtFolder, $"{name}.{kind}");

    private string Temp(string name, string kind) =>
        Path.Combine(paths.ArtFolder, $"{name}.{kind}.tmp");

    /// <summary>The key as a file name; a capital is spelled out, because the file system folds case and video IDs do not.</summary>
    internal static string FileNameOf(string trackKey) =>
        trackKey
            .Aggregate(
                new StringBuilder(),
                (name, c) =>
                    c switch
                    {
                        (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' => name.Append(c),
                        >= 'A' and <= 'Z' => name.Append('^').Append(char.ToLowerInvariant(c)),
                        _ => name.Append('~').Append(((int)c).ToString("x4")),
                    }
            )
            .ToString();

    public void Dispose()
    {
        _running.Dispose();
        _asking.Dispose();
        foreach (var turn in _tracks.Values)
            turn.Dispose();
    }
}
