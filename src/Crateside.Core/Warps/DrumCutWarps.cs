using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AbleKit.Analysis;
using Crateside.Core.Samples;
using Microsoft.Extensions.Options;

namespace Crateside.Core.Warps;

/// <summary>
/// Gives the DrumSep cuts under the kept warp guides their song's warp once Live has analyzed them,
/// keeping Live's own analysis (ADR 0133).
/// </summary>
public sealed class DrumCutWarps(
    CratesidePaths paths,
    SidecarWriter writer,
    WrittenWarps written,
    IOptions<WarpOptions> options,
    TimeProvider time
)
{
    private readonly Dictionary<string, string> _tried = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Lock _running = new();

    /// <summary>Where the cuts are kept, one folder per song.</summary>
    public string Folder => Path.Combine(paths.KeptWarpGuides, "DrumSep");

    /// <summary>
    /// Writes the cuts whose sidecar appeared or changed since crateside first looked, each tried again
    /// only when it or a lender changes; what was written or newly left alone.
    /// </summary>
    public IReadOnlyList<DrumCutResult> WarpNew()
    {
        lock (_running)
        {
            var since = Since();

            return options.Value.LendAutomatically ? Run(since, dryRun: false) : [];
        }
    }

    /// <summary>Every cut, however old its sidecar, which only the user asks for; dryRun writes nothing.</summary>
    public IReadOnlyList<DrumCutResult> WarpAll(bool dryRun)
    {
        lock (_running)
        {
            return Run(since: null, dryRun);
        }
    }

    private DateTime Since()
    {
        if (
            DrumCutsJsonContext.Default.DrumCutsSeen.ReadFileOrDefault(paths.DrumCutsFile) is
            { } seen
        )
            return seen.Since;

        var now = time.GetUtcNow().UtcDateTime;
        DrumCutsJsonContext.Default.DrumCutsSeen.WriteFile(
            paths.DrumCutsFile,
            new DrumCutsSeen(now)
        );

        return now;
    }

    private List<DrumCutResult> Run(DateTime? since, bool dryRun)
    {
        if (!Directory.Exists(Folder))
            return [];

        var cuts = Directory
            .EnumerateFiles(Folder, "*", SearchOption.AllDirectories)
            .Where(SampleFiles.IsAudio)
            .Where(path =>
                since is null
                || new FileInfo(StemFileName.AnalysisFor(path)) is { Exists: true } sidecar
                    && sidecar.LastWriteTimeUtc > since
            )
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (cuts is [])
            return [];

        var siblings = WarpSiblings.Scan([
            paths.StagingFolder,
            paths.LibraryFolder,
            paths.KeptWarpGuides,
        ]);
        List<DrumCutResult> results = [];

        foreach (var cut in cuts)
        {
            try
            {
                if (WarpOne(cut, siblings, since is not null, dryRun) is { } result)
                    results.Add(result);
            }
            catch (Exception ex)
                when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // Live may still be writing it; tried again next time.
                _tried.Remove(cut);
                results.Add(Left(cut, null, ex.Message));
            }
        }

        return results;
    }

    /// <param name="once">A watching pass, which says nothing of a cut it has already tried.</param>
    private DrumCutResult? WarpOne(string cut, WarpSiblings siblings, bool once, bool dryRun)
    {
        if (DrumCut.PartOf(cut) is null || WarpSiblings.Read(cut) is not { } song)
            return once ? null : Left(cut, null, "not a DrumSep cut whose tags name its upload");

        if (!AnalysisFile.TryRead(StemFileName.AnalysisFor(cut), out var analysis))
            return once ? null : Left(cut, song, "Live has not analyzed it yet");

        if (analysis.Audio.Transients is not { Count: > 0 })
            return once ? null : Left(cut, song, "its analysis holds no transients");

        var authorities = siblings.AuthoritiesFor(song);

        if (once)
        {
            var signature = string.Join(
                '|',
                authorities.Prepend(cut).Select(path => Stamp(StemFileName.AnalysisFor(path)))
            );

            if (_tried.TryGetValue(cut, out var tried) && tried == signature)
                return null;

            _tried[cut] = signature;
        }

        // A warp crateside wrote follows its lender only where a staged stem's would (ADR 0043).
        if (written.BorrowedFrom(cut) is { } lender && !IsStaged(lender))
            return once
                ? null
                : Left(cut, song, "already holds the warp crateside wrote from its song");

        if (
            analysis.Audio.OriginalFileSize != new FileInfo(cut).Length
            || analysis.Audio.HeadTable is not [.., var frames]
            || AudioLength(cut) is not { } own
            || own.Frames != frames
        )
            return Left(cut, song, "its analysis describes a different file");

        var guides = siblings
            .CutsOf(song)
            .Where(file => file.Kind is "Drums")
            .Select(file => (file.Path, Length: AudioLength(file.Path)))
            .ToList();

        // Any guide of this length will do: an older cut of the drums is kept beside a newer one.
        if (guides is [var guide, ..] && guides.All(file => file.Length != own))
            return Left(
                cut,
                song,
                $"{own.Frames} frames at {own.Rate} Hz, but the drum stem {Path.GetFileName(guide.Path)} is {guide.Length?.Frames} at {guide.Length?.Rate} Hz"
            );

        var plan = writer.PrepareOverAnalysis(cut, authorities);

        if (plan is not SidecarPlan.Ready(var sidecar))
            return
                once
                && plan is SidecarPlan.Refused(WarpOutcome.AlreadyWarped)
                && written.IsCratesides(cut)
                ? null
                : Left(cut, song, Why(plan));

        var outcome = dryRun
            ? new WarpOutcome.Written(sidecar.From!, cut)
            : writer.Commit(sidecar, cut);

        if (outcome is WarpOutcome.Written)
            return new DrumCutResult(
                cut,
                song.SourceTrackKey,
                new DrumCutOutcome.Warped(sidecar.From!, sidecar.File.Warp.Markers.Count)
            );

        _tried.Remove(cut);

        return Left(cut, song, Why(new SidecarPlan.Refused(outcome)));
    }

    private static DrumCutResult Left(string cut, SiblingFile? song, string why) =>
        new(cut, song?.SourceTrackKey, new DrumCutOutcome.Left(why));

    private static string Why(SidecarPlan plan) =>
        (plan as SidecarPlan.Refused)?.Outcome switch
        {
            WarpOutcome.AlreadyWarped => "holds a saved warp of its own, or already has the song's",
            WarpOutcome.NoWarpedSibling => "the song holds no saved warp of the user's",
            WarpOutcome.SiblingsDisagree(var siblings) =>
                $"the song's stems hold different warps ({string.Join(", ", siblings.Select(Path.GetFileName))})",
            WarpOutcome.LengthsDiffer(var sibling, var theirs, var frames) =>
                $"{frames} frames long, but {Path.GetFileName(sibling)} is {theirs}",
            WarpOutcome.Failed(var error) => error,
            _ => "not written",
        };

    private bool IsStaged(string audioPath) =>
        paths.StagingFolder is { Length: > 0 } staging
        && string.Equals(
            Path.GetDirectoryName(Path.GetFullPath(audioPath)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(staging)),
            StringComparison.OrdinalIgnoreCase
        );

    private static (long Frames, int Rate)? AudioLength(string audioPath)
    {
        try
        {
            using var file = TagLib.File.Create(audioPath);

            return file.Properties is { AudioSampleRate: > 0 and var rate, Duration: var length }
                ? ((long)Math.Round(length.TotalSeconds * rate), rate)
                : null;
        }
        catch (Exception ex)
            when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            return null;
        }
    }

    private static string Stamp(string path) =>
        new FileInfo(path) is { Exists: true } file
            ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}"
            : "-";
}

/// <summary>A part of the drum stem as DrumSep splits it.</summary>
public static partial class DrumCut
{
    /// <summary>The part's label (Kick, Snare, Hh, Toms, Ride, Crash), or null for a file that is not a DrumSep cut.</summary>
    public static string? PartOf(string audioPath) =>
        Part.Match(Path.GetFileNameWithoutExtension(audioPath)) is { Success: true } match
        && StemTagReader.Read(audioPath)?.Provenance?.Preset is { } preset
        && preset.Contains("DrumSep", StringComparison.OrdinalIgnoreCase)
            ? match.Groups["part"].Value
            : null;

    [GeneratedRegex(@"\(Drums\) \((?<part>Kick|Snare|Hh|Toms|Ride|Crash)\)$")]
    private static partial Regex Part { get; }
}

/// <param name="TrackKey">Null where the file names no upload.</param>
public sealed record DrumCutResult(
    string Path,
    [property: JsonPropertyName("videoId")] string? TrackKey,
    DrumCutOutcome Outcome
);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "outcome")]
[JsonDerivedType(typeof(Warped), "warped")]
[JsonDerivedType(typeof(Left), "left")]
public abstract record DrumCutOutcome
{
    private DrumCutOutcome() { }

    /// <param name="From">The stem whose clip and warp the cut takes.</param>
    public sealed record Warped(string From, int Markers) : DrumCutOutcome;

    public sealed record Left(string Why) : DrumCutOutcome;
}

internal sealed record DrumCutsSeen(DateTime Since);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DrumCutsSeen))]
internal sealed partial class DrumCutsJsonContext : JsonSerializerContext { }
