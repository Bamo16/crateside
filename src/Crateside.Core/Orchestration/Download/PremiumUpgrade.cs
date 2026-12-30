using System.Text.Json.Serialization;
using Crateside.Core.Ableton;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Staging;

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

    /// <summary>A new stem differs in length or rate from the one holding a warp, which could be off on it.</summary>
    LengthDiffers,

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

internal sealed record PremiumUpgradeState
{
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

    public int Total => Tracks.Count;

    public int Done => Tracks.Count(track => track.Step is UpgradeStep.Done);

    public bool Running => Tracks.Any(track => track.IsActive);
}

public interface IPremiumUpgrades
{
    event Action? Changed;

    PremiumUpgradeView Read();

    /// <summary>Brings every track below Premium up to it, or the one named; also tries its skipped ones again.</summary>
    PremiumUpgradeView Start(string? trackKey = null);

    /// <summary>Drops every track whose files have not started to be replaced.</summary>
    PremiumUpgradeView Stop();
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
    ISetLinks? sets = null,
    StageSignals? signals = null,
    TimeProvider? time = null
) : IPremiumUpgrades
{
    private const string Incoming = ".premium-new.tmp";

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _running = new(StringComparer.Ordinal);
    private PremiumUpgradeState? _state;

    /// <summary>Wakes the loop that fetches and replaces.</summary>
    public DrainSignal Work { get; } = new();

    public event Action? Changed;

    public PremiumUpgradeView Read()
    {
        PremiumUpgradeView view;
        HashSet<string> without;

        lock (_gate)
        {
            view = new()
            {
                Available = premium.Audio is PremiumAudio.Premium,
                Tracks = [.. State.Items],
            };
            without = [.. State.WithoutPremium];
        }

        return view.Available
            ? view with
            {
                Below = [.. below.Scan(without).Select(Summarize)],
            }
            : view;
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

            if (!items.Any(item => item.IsActive))
                items.RemoveAll(item =>
                    item.Step is UpgradeStep.Done || item.Skip is UpgradeSkip.NoPremium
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
                    item.Step is UpgradeStep.Fetching or UpgradeStep.Cutting
                    && !_running.Contains(item.VideoId)
                    && !IsAlive(item)
                )
                .ToArray();

            foreach (var item in dropped)
            {
                State.Items.Remove(item);
                Wipe(item.VideoId);
            }

            Write();
        }

        Changed?.Invoke();

        return Read();
    }

    /// <summary>Fetches or replaces for the next track that can be taken on; false when none can.</summary>
    public async Task<bool> AdvanceAsync(CancellationToken ct = default)
    {
        var mayFetch = premium is { Audio: PremiumAudio.Premium, Pause: null };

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

            Replace(item);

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

        if (PlaceSource(upload, source) is { } held2)
        {
            Skip(item.VideoId, UpgradeSkip.OpenInLive, held2, UpgradeStep.Fetching);

            return true;
        }

        if (upload.Files.Count is 0)
            Finish(item.VideoId);
        else
        {
            Change(
                item.VideoId,
                was =>
                    was with
                    {
                        Step = upload.Stems.Count is 0
                            ? UpgradeStep.Replacing
                            : UpgradeStep.Cutting,
                        SourceTarget = null,
                    }
            );
            signals?.Wake(JobStage.Separation);
        }

        return true;
    }

    /// <summary>
    /// The new download takes the held one's place, or is held where the track keeps no other source;
    /// answers why it could not.
    /// </summary>
    private string? PlaceSource(BelowPremiumUpload upload, string source)
    {
        var held = upload.HeldSource;
        var key = held is null ? upload.TrackKey : Path.GetFileName(Path.GetDirectoryName(held)!);
        string target;

        if (held is not null)
        {
            target = Path.ChangeExtension(held, Path.GetExtension(source));

            if (StemReplacement.IsDone(held))
            {
                RecordPremium(key);

                return null;
            }

            if (StemReplacement.IsHeld(held))
                return $"{Path.GetFileName(held)} is open";
        }
        // A kept source is the download where one is held in the library, and is replaced with the stems.
        else if (
            upload.Files.Any(file => file.IsVerbatimSource)
            || workingSet.TryGetSource(upload.TrackKey, out _)
        )
            return null;
        else
            target = Path.Combine(workingSet.Prepare(upload.TrackKey), Path.GetFileName(source));

        File.Copy(source, target + Incoming, overwrite: true);
        Change(upload.VideoId, was => was with { SourceTarget = target });

        if (held is not null)
        {
            try
            {
                deletions.Recycle(held, "replaced by Premium audio");
            }
            catch (IOException ex)
            {
                File.Delete(target + Incoming);

                return ex.Message;
            }
        }

        File.Move(target + Incoming, target, overwrite: true);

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

        if (File.Exists(target))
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
            return Fail(item.VideoId, result.Error ?? "separation failed without saying why");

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

    private void Replace(UpgradeItem item)
    {
        var replacements = item.Replacing;

        if (replacements is null)
        {
            if (below.Of(item.VideoId) is not { Files.Count: > 0 } upload)
            {
                Finish(item.VideoId);

                return;
            }

            replacements =
            [
                .. upload.Files.Select(file => new Replacement(
                    file.Path,
                    file.IsVerbatimSource ? null : BelowPremium.PresetOf(file)
                )),
            ];
        }

        var source = NewSource(item.VideoId);
        var stems = NewStems(item.VideoId, replacements.Select(one => one.Preset).OfType<string>());

        if (source is null || stems is null)
        {
            // Nothing to finish a half-done replacement with, so the old files go back first.
            StemReplacement.Restore(replacements);
            var back = source is null ? UpgradeStep.Fetching : UpgradeStep.Cutting;
            Change(item.VideoId, was => was with { Step = back, Replacing = null });
            signals?.Wake(JobStage.Separation);

            return;
        }

        string AudioFor(Replacement one) => one.Preset is { } preset ? stems[preset] : source;

        foreach (
            var one in replacements.Where(one =>
                File.Exists(one.Path) && !StemReplacement.IsDone(one.Path)
            )
        )
        {
            var name = Path.GetFileName(one.Path);
            var audio = AudioFor(one);

            if (
                !Path.GetExtension(one.Path)
                    .Equals(Path.GetExtension(audio), StringComparison.OrdinalIgnoreCase)
            )
            {
                Skip(
                    item.VideoId,
                    UpgradeSkip.Failed,
                    $"{name} is in another format than the new audio",
                    resumeAt: null
                );

                return;
            }

            // A warp is carried over only onto audio of the very same length and rate.
            if (
                File.Exists(StemFileName.AnalysisFor(one.Path))
                && (
                    StemReplacement.Shape(one.Path) is not { } old
                    || StemReplacement.Shape(audio) != old
                )
            )
            {
                Skip(
                    item.VideoId,
                    UpgradeSkip.LengthDiffers,
                    $"the new audio for {name} differs in length or sample rate",
                    resumeAt: null
                );
                Wipe(item.VideoId);

                return;
            }
        }

        if (OpenSetUsing(replacements) is { } open)
        {
            Skip(item.VideoId, UpgradeSkip.OpenInLive, open, UpgradeStep.Replacing);

            return;
        }

        Change(item.VideoId, was => was with { Replacing = replacements });

        if (
            StemReplacement.Apply(
                replacements,
                AudioFor,
                Path.Combine(Folder(item.VideoId), "tagging"),
                deletions
            ) is
            { } problem
        )
        {
            var held = replacements.Any(one => StemReplacement.IsHeld(one.Path));
            Skip(
                item.VideoId,
                held ? UpgradeSkip.OpenInLive : UpgradeSkip.Failed,
                problem,
                UpgradeStep.Replacing
            );

            return;
        }

        Finish(item.VideoId);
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
            was => was with { Step = UpgradeStep.Done, Replacing = null, SourceTarget = null }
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
                }
        );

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

        Changed?.Invoke();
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

        Changed?.Invoke();
    }

    private void Wake()
    {
        Work.Wake();
        signals?.Wake(JobStage.Separation);
        Changed?.Invoke();
    }

    private PremiumUpgradeState State =>
        _state ??=
            PremiumUpgradeJsonContext.Default.PremiumUpgradeState.ReadFileOrDefault(
                paths.PremiumUpgradesFile
            ) ?? new();

    // Not caught: a step that cannot be written down is not taken.
    private void Write() =>
        PremiumUpgradeJsonContext.Default.PremiumUpgradeState.WriteFile(
            paths.PremiumUpgradesFile,
            State
        );
}
