using System.Text.Json;
using System.Text.Json.Serialization;
using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Staging;
using Crateside.Core.Warps;

namespace Crateside.Core.Orchestration.Download;

/// <summary>Where one track's upgrade is: what it does next, or how it ended.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpgradeStep>))]
public enum UpgradeStep
{
    /// <summary>To fetch the video again and put it where the old download is.</summary>
    Fetching,

    /// <summary>In the separation line, waiting for its stems to be cut again.</summary>
    Cutting,

    /// <summary>To replace the old stems and kept source with the new ones.</summary>
    Replacing,

    Done,

    Skipped,
}

/// <summary>Why a track was skipped.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpgradeSkip>))]
public enum UpgradeSkip
{
    /// <summary>A file is open; asking again replaces it without another cut.</summary>
    OpenInLive,

    /// <summary>The upload offers no Premium audio, and is left out from now on.</summary>
    NoPremium,

    /// <summary>A new file differs from the old one in rate, or in length by more than its end can make up.</summary>
    LengthDiffers,

    /// <summary>The new audio starts at another moment than the audio a warp was made on, or could not be shown to start at the same one.</summary>
    DoesNotLineUp,

    Failed,
}

/// <summary>One track the user asked to have brought up to Premium.</summary>
public sealed record UpgradeItem
{
    /// <summary>The upload fetched again.</summary>
    public required string VideoId { get; init; }

    public required string TrackKey { get; init; }

    public required string Title { get; init; }

    public UpgradeStep Step { get; init; }

    public UpgradeSkip? Skip { get; init; }

    public string? Detail { get; init; }

    /// <summary>The step a skipped track takes up again when asked.</summary>
    public UpgradeStep? ResumeAt { get; init; }

    /// <summary>Whether it is being fetched, cut or replaced now, rather than waiting its turn.</summary>
    public bool Busy { get; init; }

    /// <summary>When its files were all replaced.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>How many files were replaced, the download among them.</summary>
    public int Replaced { get; init; }

    /// <summary>Where the new download is going, so a stop between the old going and it landing is finished.</summary>
    public string? SourceTarget { get; init; }

    /// <summary>The files being replaced, written down before the first one is touched.</summary>
    public IReadOnlyList<Replacement>? Replacing { get; init; }

    /// <summary>The separation, which outlives crateside and still holds the GPU after a restart.</summary>
    public int? ProcessId { get; init; }

    public DateTimeOffset? ProcessStartedAt { get; init; }

    [JsonIgnore]
    public bool IsActive => Step is not (UpgradeStep.Done or UpgradeStep.Skipped);
}

/// <summary>The item of a row's track, for what the pages say of it while it is brought up.</summary>
public static class UpgradeWords
{
    public static string Chip(UpgradeItem item) =>
        item.Step switch
        {
            UpgradeStep.Fetching => "premium · downloading",
            UpgradeStep.Cutting => "premium · separating",
            _ => "premium · replacing",
        };
}

/// <summary>How far a run had come when <em>Stop</em> ended it.</summary>
public sealed record StoppedRun(int Done, int Total);

internal sealed record PremiumUpgradeState
{
    public StoppedRun? Stopped { get; set; }

    public List<string> WithoutPremium { get; init; } = [];

    public List<UpgradeItem> Items { get; init; } = [];
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(PremiumUpgradeState))]
internal sealed partial class PremiumUpgradeJsonContext : JsonSerializerContext { }

/// <summary>A track below Premium, and what bringing it up costs.</summary>
public sealed record BelowPremiumTrack
{
    [JsonPropertyName("videoId")]
    public required string TrackKey { get; init; }

    public required string SourceVideoId { get; init; }

    public required string Title { get; init; }

    public bool InLibrary { get; init; }

    /// <summary>Stems and kept sources that would be replaced; 0 where only the download is below.</summary>
    public int Files { get; init; }

    public int Passes { get; init; }

    public double EstimateSeconds { get; init; }

    public string? FormatId { get; init; }
}

/// <summary>What is below Premium, and how far the upgrade asked for has come.</summary>
public sealed record PremiumUpgradeView
{
    /// <summary>False with Non-premium chosen, when nothing is counted and nothing can be started.</summary>
    public required bool Available { get; init; }

    public IReadOnlyList<BelowPremiumTrack> Below { get; init; } = [];

    public int Count => Below.Count;

    public int Passes => Below.Sum(track => track.Passes);

    public double EstimateSeconds => Below.Sum(track => track.EstimateSeconds);

    /// <summary>The tracks of the upgrade asked for, in the order it takes them.</summary>
    public IReadOnlyList<UpgradeItem> Tracks { get; init; } = [];

    /// <summary>Set by <em>Stop</em> until the next run.</summary>
    public StoppedRun? Stopped { get; init; }

    /// <summary>What can hold a track's run up, for the line its page gives it.</summary>
    [JsonIgnore]
    public bool DownloadsPaused { get; init; }

    [JsonIgnore]
    public bool SeparationPaused { get; init; }

    public int Total => Tracks.Count;

    public int Done => Tracks.Count(track => track.Step is UpgradeStep.Done);

    public bool Running => Tracks.Any(track => track.IsActive);
}

public interface IPremiumUpgrades
{
    event Action? Changed;

    PremiumUpgradeView Read();

    /// <summary>The same without looking through the library: the run as it is now over the tracks below as last found, or null before they have been.</summary>
    PremiumUpgradeView? Held => null;

    /// <summary>Brings every track below Premium up to it, or the one named; also tries its skipped ones again.</summary>
    PremiumUpgradeView Start(string? trackKey = null);

    /// <summary>Drops every track not yet being cut or replaced, a download made ahead with it.</summary>
    PremiumUpgradeView Stop();

    /// <summary>Takes the tracks skipped for a file open in Live up again, and starts no other.</summary>
    PremiumUpgradeView Retry();
}

/// <summary>
/// Brings tracks below Premium up to it when the user asks (ADR 0128): the same video fetched again,
/// its stems cut again in the separation line, and each file replaced where it is. Every step is
/// written down before the next, so a stop or a failure is carried on from where it was.
/// </summary>
public sealed class PremiumUpgrade(
    CratesidePaths paths,
    PremiumSession premium,
    BelowPremium below,
    DownloadRunner downloads,
    ISourceCutter cutter,
    PresetCatalogReader catalogs,
    WorkingSet workingSet,
    Ledger.LedgerStore ledger,
    DeletionLog deletions,
    IProcessProbe probe,
    IAudioDecoder decoder,
    ISetLinks? sets = null,
    StageSignals? signals = null,
    TimeProvider? time = null,
    StageHub? hub = null,
    DrainControl? separation = null,
    BeatReader? beats = null,
    AudioFit? fit = null
) : IPremiumUpgrades
{
    private const string Incoming = ".premium-new.tmp";

    /// <summary>One AAC frame, which is what a download's length can be padded by.</summary>
    private const int AacFrame = 1024;

    private readonly AudioFit _fit = fit ?? new AudioFit(new ProcessRunner());
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _running = new(StringComparer.Ordinal);
    private PremiumUpgradeState? _state;
    private bool _undone;

    /// <summary>Wakes the loop that fetches and replaces.</summary>
    public DrainSignal Work { get; } = new();

    public event Action? Changed;

    /// <summary>Tracks of the upgrade asked for that still have their download to make.</summary>
    public int AwaitingDownload
    {
        get
        {
            lock (_gate)
                return State.Items.Count(item => item.Step is UpgradeStep.Fetching);
        }
    }

    /// <summary>The tracks of the upgrade asked for, without reading what is below Premium.</summary>
    public IReadOnlyList<UpgradeItem> Items
    {
        get
        {
            lock (_gate)
                return [.. State.Items.Select(item => item with { Busy = IsWorked(item) })];
        }
    }

    /// <summary>The tracks below premium as last found, which takes a read of every file's tags.</summary>
    private volatile IReadOnlyList<BelowPremiumTrack>? _below;

    public PremiumUpgradeView? Held
    {
        get
        {
            var view = Now(out _);

            return !view.Available ? view
                : _below is { } held ? view with { Below = held }
                : null;
        }
    }

    public PremiumUpgradeView Read()
    {
        var view = Now(out var without);

        return view.Available
            ? view with
            {
                Below = _below = [.. below.Scan(without).Select(Summarize)],
            }
            : view;
    }

    /// <summary>The run as it is now, without the tracks below.</summary>
    private PremiumUpgradeView Now(out HashSet<string> without)
    {
        lock (_gate)
        {
            without = [.. State.WithoutPremium];

            return new()
            {
                Available = premium.Audio is PremiumAudio.Premium,
                Tracks = [.. State.Items.Select(item => item with { Busy = IsWorked(item) })],
                Stopped = State.Stopped,
                DownloadsPaused = premium.Pause is not null,
                SeparationPaused = separation?.IsPaused is true,
            };
        }
    }

    public PremiumUpgradeView Start(string? trackKey = null)
    {
        if (premium.Audio is not PremiumAudio.Premium)
            return Read();

        HashSet<string> without;

        lock (_gate)
            without = [.. State.WithoutPremium];

        var wanted = below
            .Scan(without)
            .Where(upload =>
                trackKey is null || upload.TrackKey == trackKey || upload.VideoId == trackKey
            )
            .ToArray();

        lock (_gate)
        {
            var items = State.Items;
            State.Stopped = null;

            // The last run's summary goes when the next one starts.
            if (!items.Any(item => item.IsActive))
                items.RemoveAll(item =>
                    item.Step is UpgradeStep.Done
                    || item is { Step: UpgradeStep.Skipped, ResumeAt: null }
                );

            // A track skipped with its new files ready is taken up where it was, counted or not.
            for (var i = 0; i < items.Count; i++)
                if (
                    items[i] is { Step: UpgradeStep.Skipped, ResumeAt: { } step } skipped
                    && (
                        trackKey is null
                        || skipped.TrackKey == trackKey
                        || skipped.VideoId == trackKey
                    )
                )
                    items[i] = skipped with
                    {
                        Step = step,
                        Skip = null,
                        Detail = null,
                        ResumeAt = null,
                    };

            foreach (var upload in wanted)
            {
                if (items.Any(item => item.VideoId == upload.VideoId && item.IsActive))
                    continue;

                items.RemoveAll(item => item.VideoId == upload.VideoId);
                Wipe(upload.VideoId);
                items.Add(
                    new UpgradeItem
                    {
                        VideoId = upload.VideoId,
                        TrackKey = upload.TrackKey,
                        Title = TitleOf(upload),
                    }
                );
            }

            Write();
        }

        Wake();

        return Read();
    }

    public PremiumUpgradeView Stop()
    {
        lock (_gate)
        {
            var dropped = State
                .Items.Where(item =>
                    item.Step is UpgradeStep.Fetching
                    || item.Step is UpgradeStep.Cutting && !IsWorked(item)
                )
                .ToArray();

            if (dropped.Length > 0)
                State.Stopped = new StoppedRun(
                    State.Items.Count(item => item.Step is UpgradeStep.Done),
                    State.Items.Count
                );

            foreach (var item in dropped)
            {
                State.Items.Remove(item);

                // A download in flight wipes its own folder when it comes back.
                if (!_running.Contains(item.VideoId))
                    Wipe(item.VideoId);
            }

            Write();
        }

        Announce();

        return Read();
    }

    public PremiumUpgradeView Retry()
    {
        if (premium.Audio is not PremiumAudio.Premium)
            return Read();

        lock (_gate)
        {
            for (var i = 0; i < State.Items.Count; i++)
                if (State.Items[i] is { Skip: UpgradeSkip.OpenInLive, ResumeAt: { } step } skipped)
                    State.Items[i] = skipped with
                    {
                        Step = step,
                        Skip = null,
                        Detail = null,
                        ResumeAt = null,
                    };

            Write();
        }

        Wake();

        return Read();
    }

    /// <summary>Fetches or replaces for the next track that can be taken on; false when none can.</summary>
    public async Task<bool> AdvanceAsync(CancellationToken ct = default)
    {
        if (!_undone)
        {
            StemReplacement.RestoreAll(
                [
                    paths.StagingFolder,
                    paths.LibraryFolder,
                    paths.StemsKeyIdentified,
                    paths.StemsUnresolvedKey,
                    paths.WorkingFolder,
                ],
                KeepBeats
            );
            _undone = true;
        }

        var mayFetch = premium is { Audio: PremiumAudio.Premium, Pause: null } && !HoldsOneAhead();

        if (
            Claim(item =>
                item.Step is UpgradeStep.Replacing || mayFetch && item.Step is UpgradeStep.Fetching
            )
            is not { } item
        )
            return false;

        try
        {
            if (item.Step is UpgradeStep.Fetching)
                return await FetchAsync(item, ct);

            await ReplaceAsync(item, ct);

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Skip(item.VideoId, UpgradeSkip.Failed, ex.Message, item.Step);

            return true;
        }
        finally
        {
            Release(item.VideoId);
        }
    }

    private bool IsWorked(UpgradeItem item) => _running.Contains(item.VideoId) || IsAlive(item);

    /// <summary>One track is downloaded ahead of the one being cut, and no more.</summary>
    private bool HoldsOneAhead()
    {
        lock (_gate)
            return State.Items.Any(item => item.Step is UpgradeStep.Cutting && !IsWorked(item));
    }

    private bool IsWanted(string videoId)
    {
        lock (_gate)
            return State.Items.Any(item => item.VideoId == videoId && item.IsActive);
    }

    /// <summary>The next track waiting for its cut.</summary>
    public UpgradeItem? NextCut()
    {
        lock (_gate)
            return State.Items.FirstOrDefault(item => item.Step is UpgradeStep.Cutting);
    }

    /// <summary>Whether a cut started before a restart is still running.</summary>
    public bool HoldsGpu()
    {
        lock (_gate)
            return State.Items.Any(item => !_running.Contains(item.VideoId) && IsAlive(item));
    }

    /// <summary>Cuts one track's stems from its new source, beside the old ones.</summary>
    public async Task<SeparationResult> CutAsync(string videoId, CancellationToken ct = default)
    {
        if (
            Claim(item => item.VideoId == videoId && item.Step is UpgradeStep.Cutting)
            is not { } item
        )
            return SeparationResult.Canceled("no longer waiting for its cut");

        // The track claimed for the GPU is no longer the one ahead, so the next may be fetched.
        Work.Wake();
        Announce();

        try
        {
            return await CutAsync(item, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Skip(videoId, UpgradeSkip.Failed, ex.Message, UpgradeStep.Cutting);

            return SeparationResult.Failed(ex.Message);
        }
        finally
        {
            Release(videoId);
        }
    }

    private async Task<bool> FetchAsync(UpgradeItem item, CancellationToken ct)
    {
        Land(item);

        var upload = below.Of(item.VideoId);
        var source = NewSource(item.VideoId);

        if (source is null)
        {
            if (upload is null)
            {
                Finish(item.VideoId);

                return true;
            }

            var part = Path.Combine(Folder(item.VideoId), "source-part");
            Delete(part);
            Directory.CreateDirectory(part);

            // Fetched before a stop dropped the track: the new file is already in the old one's place.
            if (upload.HeldSource is { } held && StemReplacement.IsDone(held))
                File.Copy(held, Path.Combine(part, Path.GetFileName(held)));
            else
            {
                var fetched = await downloads.RunAsync(
                    $"https://music.youtube.com/watch?v={item.VideoId}",
                    part,
                    ct: ct,
                    premiumOnly: true
                );

                // The session is at fault: the pause takes over and the track waits.
                if (fetched.PausedFor is not null)
                    return false;

                if (!IsWanted(item.VideoId))
                {
                    Wipe(item.VideoId);

                    return true;
                }

                if (fetched.NoPremium is not null)
                {
                    lock (_gate)
                        State.WithoutPremium.Add(item.VideoId);

                    Skip(item.VideoId, UpgradeSkip.NoPremium, fetched.Error, resumeAt: null);

                    return true;
                }

                if (!fetched.IsSuccess)
                {
                    Skip(item.VideoId, UpgradeSkip.Failed, fetched.Error, UpgradeStep.Fetching);

                    return true;
                }
            }

            Directory.Move(part, Path.Combine(Folder(item.VideoId), "source"));
            source =
                NewSource(item.VideoId)
                ?? throw new IOException("the download wrote no file where it was asked to");
        }

        if (!StemReplacement.IsDone(source))
        {
            Delete(Path.Combine(Folder(item.VideoId), "source"));

            throw new IOException("the new download does not record a Premium format");
        }

        if (upload is null)
        {
            Finish(item.VideoId);

            return true;
        }

        // The old download stays where it is until the stems are ready to go with it.
        Change(
            item.VideoId,
            was =>
                was with
                {
                    Step = upload.Stems.Count is 0 ? UpgradeStep.Replacing : UpgradeStep.Cutting,
                }
        );
        signals?.Wake(JobStage.Separation);

        return true;
    }

    /// <summary>
    /// Where the new download goes: the held one's place, or a new held copy where the track keeps no
    /// other source. Null where there is nothing to put down.
    /// </summary>
    private string? SourceTargetFor(BelowPremiumUpload upload, string source)
    {
        // One in the same format is replaced where it is, with the stems.
        if (upload.HeldSource is { } held)
            return StemReplacement.IsDone(held) || SameFormat(held, source)
                ? null
                : Path.ChangeExtension(held, Path.GetExtension(source));

        // A kept source is the download where one is held in the library, and is replaced with the stems.
        return
            upload.Files.Any(file => file.IsVerbatimSource)
            || workingSet.TryGetSource(upload.TrackKey, out _)
            ? null
            : Path.Combine(workingSet.Prepare(upload.TrackKey), Path.GetFileName(source));
    }

    private static bool SameFormat(string one, string other) =>
        Path.GetExtension(one).Equals(Path.GetExtension(other), StringComparison.OrdinalIgnoreCase);

    /// <summary>Puts the staged download in the old one's place, which goes to the Recycle Bin; answers why it could not.</summary>
    private string? PlaceSource(BelowPremiumUpload upload, string? target)
    {
        var held = upload.HeldSource;
        var key = held is null ? upload.TrackKey : Path.GetFileName(Path.GetDirectoryName(held)!);

        if (target is null)
        {
            if (held is not null && StemReplacement.IsDone(held))
                RecordPremium(key);

            return null;
        }

        if (held is not null)
        {
            try
            {
                deletions.Recycle(held, "replaced by Premium audio");
            }
            catch (IOException ex)
            {
                return ex.Message;
            }
        }

        File.Move(target + Incoming, target, overwrite: true);

        if (held is not null)
        {
            beats?.Moved(held, target);
            KeepBeats(target);
        }

        if (held is null)
            workingSet.RecordLeftStaging(key, _time.GetUtcNow(), adHoc: true);

        RecordPremium(key);

        return null;
    }

    /// <summary>Finishes a source a stop caught between the old one going and the new one landing.</summary>
    private void Land(UpgradeItem item)
    {
        if (item.SourceTarget is not { } target || !File.Exists(target + Incoming))
            return;

        // While the old download is still there, the new one is staged again when its turn to land comes.
        if (Directory.EnumerateFiles(Path.GetDirectoryName(target)!).Any(SampleFiles.IsAudio))
            File.Delete(target + Incoming);
        else
        {
            File.Move(target + Incoming, target);
            RecordPremium(Path.GetFileName(Path.GetDirectoryName(target)!));
        }
    }

    private void RecordPremium(string key) =>
        workingSet.SaveAcquisition(
            key,
            new Acquisition
            {
                PremiumStatus = PremiumStatus.Premium,
                IsPremium = true,
                IsAccepted = true,
            }
        );

    private async Task<SeparationResult> CutAsync(UpgradeItem item, CancellationToken ct)
    {
        var upload = below.Of(item.VideoId);

        if (upload is null || upload.Stems.Count is 0)
            return Cut(item.VideoId, []);

        if (NewSource(item.VideoId) is not { } source)
        {
            Change(item.VideoId, was => was with { Step = UpgradeStep.Fetching });
            Wake();

            return SeparationResult.Canceled("the new download is gone");
        }

        if (upload.Stems.FirstOrDefault(stem => BelowPremium.PresetOf(stem) is null) is { } unnamed)
            return Fail(
                item.VideoId,
                $"{Path.GetFileName(unnamed.Path)} does not say which preset cut it; cut it again from the track's stems"
            );

        var formats = upload
            .Stems.Select(stem => Path.GetExtension(stem.Path).TrimStart('.').ToLowerInvariant())
            .Distinct()
            .ToArray();

        if (formats is not ["flac" or "wav"])
            return Fail(item.VideoId, "its stems are not all in one format that can be cut again");

        var (names, guide) = upload.Cut();
        var catalog = await catalogs.ReadAsync(ct);
        List<string> presets = [];

        foreach (var name in names)
        {
            if (!catalog.TryGetId(name, out var id))
                return Fail(item.VideoId, $"StemForge cannot be asked for {name}");

            presets.Add(id);
        }

        // A stem is as long as what it is cut from, so a track that would be skipped is not cut first.
        if (
            StemReplacement.Shape(source) is { } shape
            && upload.Files.FirstOrDefault(file => !LengthFits(file.Path, shape)) is { } other
        )
        {
            SkipForLength(item.VideoId, other.Path);

            return SeparationResult.Canceled("the new audio differs in length");
        }

        if (NewStems(upload) is { } ready)
            return Cut(item.VideoId, ready.Values);

        var into = Path.Combine(Folder(item.VideoId), "cut");
        Delete(into);
        Directory.CreateDirectory(into);

        var result = await cutter.CutAsync(
            source,
            into,
            new SeparationRecipe
            {
                Presets = presets,
                ExtractDrums = guide,
                Format = formats[0],
            },
            item.TrackKey,
            (process, startedAt) =>
                Change(
                    item.VideoId,
                    was => was with { ProcessId = process, ProcessStartedAt = startedAt }
                ),
            ct
        );

        if (result.Outcome is SeparationOutcome.Refused)
            return result;

        if (result.Outcome is not SeparationOutcome.Succeeded)
        {
            // Whatever it wrote may be cut short, tags and all, so none of it is taken up later.
            Delete(into);

            return Fail(item.VideoId, result.Error ?? "separation failed without saying why");
        }

        return NewStems(upload) is { } made
            ? Cut(item.VideoId, made.Values)
            : Fail(item.VideoId, "separation did not write every stem as Premium audio");
    }

    private SeparationResult Cut(string videoId, IEnumerable<string> stems)
    {
        Change(
            videoId,
            was =>
                was with
                {
                    Step = UpgradeStep.Replacing,
                    ProcessId = null,
                    ProcessStartedAt = null,
                }
        );
        Wake();

        return SeparationResult.Succeeded([.. stems]);
    }

    private SeparationResult Fail(string videoId, string why)
    {
        Skip(videoId, UpgradeSkip.Failed, why, UpgradeStep.Cutting);

        return SeparationResult.Failed(why);
    }

    /// <summary>The new stem for each preset to be replaced, or null while one is missing.</summary>
    private Dictionary<string, string>? NewStems(BelowPremiumUpload upload) =>
        NewStems(upload.VideoId, upload.Stems.Select(BelowPremium.PresetOf).OfType<string>());

    private Dictionary<string, string>? NewStems(string videoId, IEnumerable<string> presets)
    {
        var into = Path.Combine(Folder(videoId), "cut");
        var cut = Directory.Exists(into)
            ? Directory
                .EnumerateFiles(into, "*", SearchOption.AllDirectories)
                .Where(file => SampleFiles.IsAudio(file) && StemReplacement.IsDone(file))
                .Select(file => (Path: file, Preset: StemTagReader.PresetOf(file)))
                .ToArray()
            : [];
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preset in presets)
        {
            var made = cut.FirstOrDefault(file =>
                StagedFile.IsWarpGuidePreset(preset)
                    ? StagedFile.IsWarpGuidePreset(file.Preset)
                    : preset.Equals(file.Preset, StringComparison.OrdinalIgnoreCase)
            );

            if (made.Path is null)
                return null;

            found[preset] = made.Path;
        }

        return found;
    }

    private async Task ReplaceAsync(UpgradeItem item, CancellationToken ct)
    {
        // A stop partway is undone first, so every file is where it was before anything is looked at.
        if (item.Replacing is { } begun)
            StemReplacement.Restore(begun, KeepBeats);

        Land(item);

        if (below.Of(item.VideoId) is not { } upload)
        {
            Finish(item.VideoId);

            return;
        }

        var source = NewSource(item.VideoId);
        var replacements = FilesOf(upload, source);

        // A file moved since the list was made is in the new one, under the name it has now.
        if (item.Replacing is { } listed)
            replacements =
            [
                .. listed
                    .Where(one => File.Exists(one.Path))
                    .UnionBy(replacements, one => one.Path, StringComparer.OrdinalIgnoreCase),
            ];

        var stems = upload.Stems.All(stem => BelowPremium.PresetOf(stem) is not null)
            ? NewStems(item.VideoId, replacements.Select(one => one.Preset).OfType<string>())
            : null;

        // Nothing to put down and no file to replace.
        if (replacements.Count is 0 && source is null)
        {
            if (upload.HeldSource is { } done && StemReplacement.IsDone(done))
            {
                RecordPremium(Path.GetFileName(Path.GetDirectoryName(done)!));
                Finish(item.VideoId);
            }
            else
                Change(item.VideoId, was => was with { Step = UpgradeStep.Fetching });

            return;
        }

        if (source is null || stems is null)
        {
            // Nothing to finish a half-done replacement with, so the old files go back first.
            StemReplacement.Restore(replacements, KeepBeats);
            var back = source is null ? UpgradeStep.Fetching : UpgradeStep.Cutting;
            Change(item.VideoId, was => was with { Step = back, Replacing = null });
            signals?.Wake(JobStage.Separation);

            return;
        }

        var fitted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string AudioFor(Replacement one) =>
            fitted.TryGetValue(one.Path, out var trimmed) ? trimmed
            : one.Preset is { } preset ? stems[preset]
            : source;

        var pending = replacements
            .Where(one => File.Exists(one.Path) && !StemReplacement.IsDone(one.Path))
            .ToArray();

        foreach (var one in pending)
        {
            if (!SameFormat(one.Path, AudioFor(one)))
            {
                Skip(
                    item.VideoId,
                    UpgradeSkip.Failed,
                    $"{Path.GetFileName(one.Path)} is in another format than the new audio",
                    resumeAt: null
                );
                Wipe(item.VideoId);

                return;
            }

            // The held download is no file of the user's, and nothing they made stands on it alone.
            if (
                one.Path != upload.HeldSource
                && (
                    StemReplacement.Shape(AudioFor(one)) is not { } made
                    || !LengthFits(one.Path, made)
                )
            )
            {
                SkipForLength(item.VideoId, one.Path);

                return;
            }
        }

        if (SkipIfOpen(item, upload, replacements))
            return;

        var seen = pending.Select(one => FileStamp.Of(one.Path)).ToArray();
        var warped = pending.Where(IsWarped).ToArray();

        foreach (var audio in stems.Values.Append(source).Distinct())
            if (!await IsWholeAsync(audio, ct))
            {
                Skip(
                    item.VideoId,
                    UpgradeSkip.Failed,
                    $"the new audio in {Path.GetFileName(audio)} is damaged, and will be made again",
                    UpgradeStep.Fetching
                );
                Wipe(item.VideoId);

                return;
            }

        var adjusted = await FitAsync(item.VideoId, upload, pending, AudioFor, fitted, ct);
        var measured = false;
        Replacement? unmeasured = null;

        // A shift at the start could pass for a difference at the end, so an adjusted file is checked too.
        foreach (var one in warped.Union(adjusted))
        {
            if (await MisalignmentAsync(one.Path, AudioFor(one), ct) is not { } off)
                measured = true;
            else if (off == StartCheck.Unmeasured && !warped.Contains(one))
                unmeasured = one;
            else
            {
                SkipForStart(item.VideoId, one.Path, off);

                return;
            }
        }

        // The files are cut from one source, so one that compares speaks for one too quiet to.
        if (unmeasured is not null && !measured)
        {
            SkipForStart(item.VideoId, unmeasured.Path, StartCheck.Unmeasured);

            return;
        }

        // Comparing takes a while: what was moved, changed or warped meanwhile is looked at again.
        if (seen.Any(file => file is not { Holds: true }) || pending.Except(warped).Any(IsWarped))
            return;

        if (SkipIfOpen(item, upload, replacements))
            return;

        // The new download is copied beside its place before any stem goes, so a full disk stops nothing halfway.
        var target = SourceTargetFor(upload, source);

        if (
            target is not null
            && upload.HeldSource is { } replaced
            && deletions.CannotRecycle(replaced) is { } why
        )
        {
            Skip(
                item.VideoId,
                UpgradeSkip.Failed,
                $"{Path.GetFileName(replaced)} cannot be recycled: {why}",
                UpgradeStep.Replacing
            );

            return;
        }

        if (target is not null)
            File.Copy(source, target + Incoming, overwrite: true);

        Change(item.VideoId, was => was with { Replacing = replacements, SourceTarget = target });

        if (
            StemReplacement.Apply(
                replacements,
                AudioFor,
                Path.Combine(Folder(item.VideoId), "tagging"),
                deletions,
                KeepBeats
            ) is
            { } problem
        )
        {
            var held = replacements.Any(one => StemReplacement.IsHeld(one.Path));

            if (target is not null)
                File.Delete(target + Incoming);

            Skip(
                item.VideoId,
                held ? UpgradeSkip.OpenInLive : UpgradeSkip.Failed,
                problem,
                UpgradeStep.Replacing
            );

            return;
        }

        if (PlaceSource(upload, target) is { } unplaced)
        {
            Skip(item.VideoId, UpgradeSkip.OpenInLive, unplaced, UpgradeStep.Replacing);

            return;
        }

        beats?.Save();
        Finish(item.VideoId);
    }

    /// <summary>Whether new audio of this shape can stand where the file does, as it is or with its end adjusted.</summary>
    private static bool LengthFits(string old, (long Frames, int Rate) made) =>
        StemReplacement.Shape(old) is { } was
        && was.Rate == made.Rate
        && (
            was.Frames == made.Frames
            || Math.Abs(was.Frames - made.Frames) < AacFrame && AudioFit.CanFit(old)
        );

    /// <summary>Writes new audio of each old file's length where the two differ; answers those files.</summary>
    private async Task<IReadOnlyList<Replacement>> FitAsync(
        string videoId,
        BelowPremiumUpload upload,
        IReadOnlyList<Replacement> pending,
        Func<Replacement, string> audioFor,
        Dictionary<string, string> fitted,
        CancellationToken ct
    )
    {
        var into = Path.Combine(Folder(videoId), "fitted");
        Delete(into);
        List<Replacement> adjusted = [];

        foreach (var one in pending.Where(one => one.Path != upload.HeldSource))
        {
            var made = audioFor(one);

            if (
                StemReplacement.Shape(one.Path) is not { } old
                || StemReplacement.Shape(made)?.Frames == old.Frames
            )
                continue;

            Directory.CreateDirectory(into);
            var to = Path.Combine(into, $"{adjusted.Count}{Path.GetExtension(made)}");
            await _fit.WriteAsync(made, to, old.Frames, ct);
            fitted[one.Path] = to;
            adjusted.Add(one);
        }

        return adjusted;
    }

    private void SkipForStart(string videoId, string path, string off)
    {
        Skip(
            videoId,
            UpgradeSkip.DoesNotLineUp,
            $"the new audio for {Path.GetFileName(path)} {off}",
            resumeAt: null
        );
        Wipe(videoId);
    }

    /// <summary>The files to replace, the held download among them so it is put back with the rest if one cannot be.</summary>
    private static IReadOnlyList<Replacement> FilesOf(BelowPremiumUpload upload, string? source)
    {
        IEnumerable<Replacement> files = upload.Files.Select(file => new Replacement(
            file.Path,
            file.IsVerbatimSource ? null : BelowPremium.PresetOf(file)
        ));

        return
            upload.HeldSource is { } own
            && !StemReplacement.IsDone(own)
            && source is not null
            && SameFormat(own, source)
            ? [.. files, new Replacement(own, null)]
            : [.. files];
    }

    private static bool IsWarped(Replacement one) =>
        File.Exists(StemFileName.AnalysisFor(one.Path));

    /// <summary>Whether the audio decodes to the length its header gives, which a file a power cut left does not.</summary>
    private async Task<bool> IsWholeAsync(string audio, CancellationToken ct) =>
        await decoder.DecodeAsync(audio, ct) is { } decoded
        && StemReplacement.Shape(audio) is { Frames: var frames }
        && decoded.Frames == frames;

    /// <summary>Why the warp made on the old audio may be off on the new, or null when it fits.</summary>
    private async Task<string?> MisalignmentAsync(string old, string made, CancellationToken ct)
    {
        if (
            await decoder.DecodeAsync(old, ct) is not { } before
            || await decoder.DecodeAsync(made, ct) is not { } after
        )
            return StartCheck.Unmeasured;

        return await Task.Run(() => StartCheck.Refusal(before, after, ct), ct);
    }

    /// <summary>The verdict stays, and so does the reading the auto warps stand on: nothing is detected again (ADR 0128).</summary>
    private void KeepBeats(string path) => beats?.Replaced(path);

    private void SkipForLength(string videoId, string path)
    {
        Skip(
            videoId,
            UpgradeSkip.LengthDiffers,
            $"the new audio for {Path.GetFileName(path)} differs in length or sample rate",
            resumeAt: null
        );
        Wipe(videoId);
    }

    private bool SkipIfOpen(
        UpgradeItem item,
        BelowPremiumUpload upload,
        IReadOnlyList<Replacement> replacements
    )
    {
        var open =
            OpenSetUsing(replacements)
            ?? (
                upload.HeldSource is { } held && StemReplacement.IsHeld(held)
                    ? $"{Path.GetFileName(held)} is open"
                    : null
            );

        if (open is null)
            return false;

        Skip(item.VideoId, UpgradeSkip.OpenInLive, open, UpgradeStep.Replacing);

        return true;
    }

    /// <summary>Live does not always hold a file of the set it has open, so the set is asked too.</summary>
    private string? OpenSetUsing(IReadOnlyList<Replacement> replacements)
    {
        if (sets is null)
            return null;

        var open = sets.ReadOpenSet();

        if (!open.IsRunning)
            return null;

        var using_ = sets.Using([.. replacements.Select(one => one.Path)]);

        return open.Set is { } set
            ? using_.Contains(set, StringComparer.OrdinalIgnoreCase)
                ? $"{set} is open in Ableton and uses these files"
                : null
            : using_.Count > 0
                ? "Ableton is running, but its window does not say which set is open"
                : null;
    }

    private BelowPremiumTrack Summarize(BelowPremiumUpload upload)
    {
        var (passes, estimate) = upload.Estimate();

        return new BelowPremiumTrack
        {
            TrackKey = upload.TrackKey,
            SourceVideoId = upload.VideoId,
            Title = TitleOf(upload),
            InLibrary = upload.InLibrary,
            Files = upload.Files.Count,
            Passes = passes,
            EstimateSeconds = estimate.TotalSeconds,
            FormatId = upload.FormatId,
        };
    }

    private string TitleOf(BelowPremiumUpload upload) =>
        ledger.Read().TryGetLatestByTrackKey(upload.TrackKey, out var run)
            ? $"{run.Artist} - {run.Title}"
            : upload.Title;

    private string Folder(string videoId) => Path.Combine(paths.PremiumUpgradesFolder, videoId);

    private string? NewSource(string videoId)
    {
        var folder = Path.Combine(Folder(videoId), "source");

        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).FirstOrDefault(SampleFiles.IsAudio)
            : null;
    }

    /// <summary>Throws away what was fetched and cut for a track, which holds no file of the user's.</summary>
    private void Wipe(string videoId) => Delete(Folder(videoId));

    private static void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void Finish(string videoId)
    {
        Change(
            videoId,
            was =>
                was with
                {
                    Step = UpgradeStep.Done,
                    FinishedAt = _time.GetUtcNow(),
                    Replaced = was.Replacing?.Count ?? 0,
                    Replacing = null,
                    SourceTarget = null,
                }
        );
        Wipe(videoId);
    }

    private void Skip(string videoId, UpgradeSkip skip, string? why, UpgradeStep? resumeAt) =>
        Change(
            videoId,
            was =>
                was with
                {
                    Step = UpgradeStep.Skipped,
                    Skip = skip,
                    Detail = why,
                    ResumeAt = resumeAt,
                    ProcessId = null,
                    ProcessStartedAt = null,
                    // With nothing replaced, the list is made again from what is there then.
                    Replacing = HasReplaced(was) ? was.Replacing : null,
                    SourceTarget = HasReplaced(was) ? was.SourceTarget : null,
                }
        );

    private static bool HasReplaced(UpgradeItem item) =>
        item.Replacing?.Any(one => File.Exists(one.Path) && StemReplacement.IsDone(one.Path))
            is true;

    private bool IsAlive(UpgradeItem item) =>
        item is { Step: UpgradeStep.Cutting, ProcessId: { } process }
        && probe.TryGetStartTime(process, out var startedAt)
        && (
            item.ProcessStartedAt is not { } recorded
            || Math.Abs((startedAt - recorded).TotalSeconds) < 1
        );

    private UpgradeItem? Claim(Func<UpgradeItem, bool> wanted)
    {
        lock (_gate)
        {
            var item = State.Items.FirstOrDefault(item =>
                wanted(item) && !_running.Contains(item.VideoId)
            );

            if (item is not null)
                _running.Add(item.VideoId);

            return item;
        }
    }

    private void Release(string videoId)
    {
        lock (_gate)
            _running.Remove(videoId);

        Announce();
    }

    private void Change(string videoId, Func<UpgradeItem, UpgradeItem> change)
    {
        lock (_gate)
        {
            var at = State.Items.FindIndex(item => item.VideoId == videoId);

            if (at < 0)
                return;

            State.Items[at] = change(State.Items[at]);
            Write();
        }

        Announce();
    }

    private void Announce()
    {
        Changed?.Invoke();
        hub?.Publish(new StageChange { Stage = JobStage.Download });
    }

    private void Wake()
    {
        Work.Wake();
        signals?.Wake(JobStage.Separation);
        Announce();
    }

    private PremiumUpgradeState State =>
        _state ??=
            PremiumUpgradeJsonContext.Default.PremiumUpgradeState.ReadFileOrDefault(
                paths.PremiumUpgradesFile
            ) ?? new();

    // Not caught: a step that cannot be written down is not taken. Flushed, because a power cut that
    // emptied it would leave a half-done replacement nothing knows of.
    private void Write()
    {
        var path = paths.PremiumUpgradesFile;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using (var file = File.Create($"{path}.tmp"))
        {
            JsonSerializer.Serialize(
                file,
                State,
                PremiumUpgradeJsonContext.Default.PremiumUpgradeState
            );
            file.Flush(flushToDisk: true);
        }

        File.Move($"{path}.tmp", path, overwrite: true);
    }
}
