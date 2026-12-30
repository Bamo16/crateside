using System.Collections.Concurrent;
using Crateside.Core.Library;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Staging;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;
using Microsoft.Extensions.Logging;

namespace Crateside.Core.Orchestration.Edits;

/// <summary>
/// What measuring a swap's new file against the track's current mix found, and what of the user's
/// warp could be carried onto it (ADR 0126). Held while the swap waits for the user's answer.
/// </summary>
/// <param name="Plan">The carry; null when the user made nothing worth carrying.</param>
public sealed record SwapOffer(
    string TrackKey,
    string NewTrackKey,
    string Url,
    string NewFilePath,
    string MixPath,
    OffsetReading Reading,
    CarryPlan? Plan,
    WavePeaks Peaks,
    DateTimeOffset At
)
{
    /// <summary>
    /// For a reading of <i>Edit</i>: the carry if the whole file were taken to sit on its main offset
    /// (the one most of it is on), for the user who knows the file is the same cut (#268).
    /// </summary>
    public CarryPlan? MainOffsetPlan { get; init; }

    /// <summary>The new file's length in sample frames, which a warp carried onto it is restated to.</summary>
    public int? Frames { get; init; }

    /// <summary>The main offset <see cref="MainOffsetPlan"/> lines the file up at, in samples.</summary>
    public int? MainOffset { get; init; }

    /// <summary>Whether <i>Line up and carry</i> is offered: an edit with something to carry at its main offset.</summary>
    public bool CanCarryAtMainOffset => MainOffsetPlan is { CarriesAnything: true };

    /// <summary>
    /// Where the new file's first sample falls on the mix's time axis when it lines up with the mix,
    /// so the warp view and the player can place it as an aligned added source (ADR 0111, rule 22);
    /// null when it does not line up, in which case it is only to be listened to.
    /// </summary>
    public double? LaneShift =>
        Reading is { Verdict: OffsetVerdict.Aligned, Offset: { } offset }
            ? (double)offset / Reading.SampleRate
            : null;

    /// <summary>Whether <i>Align and carry</i> is offered: something of what the user made can be carried.</summary>
    public bool CanCarry => Plan is { CarriesAnything: true };

    /// <summary>Whether the known speed changes can be tried: the reading is an edit or not the same recording, and they have not been.</summary>
    public bool CanRetryAtKnownSpeeds =>
        Reading
            is {
                SpeedsTried: false,
                Verdict: OffsetVerdict.Edit or OffsetVerdict.NotTheSameRecording,
            };
}

/// <summary>Where a swap's measurement is: the new file is fetched first, then compared with the mix.</summary>
public enum SwapPhase
{
    Downloading,
    Measuring,
}

/// <summary>
/// Downloads a swap's new file and measures it against the current mix before anything is recycled
/// or separated, so nothing is lost and no GPU is spent while the user decides (ADR 0126, rules 1
/// and 2). One offer per track, in memory: a restart asks again.
/// </summary>
public sealed class SwapOffers(
    DownloadRunner downloads,
    IAudioDecoder decoder,
    ISourceLocator sources,
    CratesidePaths paths,
    IStagedFiles staged,
    StemWarpReader warps,
    TimeProvider clock,
    ILibraryFiles? library = null,
    ILogger<SwapOffers>? log = null,
    TrackInstructionStore? instructions = null
)
{
    /// <summary>The most columns the new file's lane envelope is drawn from.</summary>
    public const int PeakColumns = 65_536;

    private readonly ConcurrentDictionary<string, SwapOffer> _offers = new(StringComparer.Ordinal);

    /// <summary>The id the player and the audio endpoint know the new file by.</summary>
    public const string PlayableId = "swap-candidate";

    /// <summary>Holds an offer made elsewhere (tests).</summary>
    internal void Put(SwapOffer offer) => _offers[offer.TrackKey] = offer;

    private readonly ConcurrentDictionary<string, string> _measuring = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _problems = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SwapPhase> _phases = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (int Done, int Total)> _progress = new(
        StringComparer.Ordinal
    );

    // The run measuring each track, on its own token: only Discard or a new run ends it.
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _runs = new(
        StringComparer.Ordinal
    );

    /// <summary>Raised with the track's key when a measurement starts and when it ends.</summary>
    public event Action<string>? Changed;

    public SwapOffer? Of(string trackKey) => _offers.GetValueOrDefault(trackKey);

    /// <summary>The new URL being downloaded and measured for the track, or null.</summary>
    public string? MeasuringUrl(string trackKey) => _measuring.GetValueOrDefault(trackKey);

    /// <summary>Which step the measurement of the track is at, or null when none runs.</summary>
    public SwapPhase? PhaseOf(string trackKey) =>
        _phases.TryGetValue(trackKey, out var phase) ? phase : null;

    /// <summary>The windows of the new file correlated so far, of how many; null before the first or when none is measuring.</summary>
    public (int Done, int Total)? ProgressOf(string trackKey) =>
        _progress.TryGetValue(trackKey, out var progress) ? progress : null;

    /// <summary>Why the last measurement could not be made, for the page.</summary>
    public string? ProblemOf(string trackKey) => _problems.GetValueOrDefault(trackKey);

    /// <summary>
    /// Starts downloading the new file and measuring it, on the app's own time: leaving the page
    /// does not stop it, and the result waits here. Only <see cref="Discard"/> (Cancel, a different
    /// URL) ends it. The same URL already measuring or held is left alone. The task ends with the
    /// offer, or null when the swap cannot be measured (the current mix is not on disk, the
    /// download failed): the swap is then the ordinary one.
    /// </summary>
    public Task<SwapOffer?> BeginMeasure(string trackKey, string newTrackKey, string url)
    {
        if (
            string.Equals(
                MeasuringUrl(trackKey) ?? Of(trackKey)?.Url,
                url,
                StringComparison.Ordinal
            )
        )
            return Task.FromResult(Of(trackKey));

        Discard(trackKey);

        var run = new CancellationTokenSource();
        _runs[trackKey] = run;

        return Task.Run(() => MeasureAsync(trackKey, newTrackKey, url, run));
    }

    private async Task<SwapOffer?> MeasureAsync(
        string trackKey,
        string newTrackKey,
        string url,
        CancellationTokenSource run
    )
    {
        var ct = run.Token;

        _problems.TryRemove(trackKey, out _);
        log?.LogInformation(
            "Swap of {Track}: measuring {Url} against the current mix",
            trackKey,
            url
        );

        if (sources.PathOf(trackKey) is not { } mixPath)
        {
            _problems[trackKey] =
                "The current mix is not on disk, so the new file cannot be measured against it.";
            log?.LogInformation("Swap of {Track}: the current mix is not on disk", trackKey);
            Finish(trackKey, run);

            return null;
        }

        _measuring[trackKey] = url;
        _phases[trackKey] = SwapPhase.Downloading;
        Changed?.Invoke(trackKey);

        try
        {
            var folder = Path.Combine(paths.SwapCandidatesFolder, newTrackKey);

            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);

            Directory.CreateDirectory(folder);

            var result = await downloads.RunAsync(url, folder, ct: ct);

            if (result is not { IsSuccess: true, Path: { } file })
            {
                _problems[trackKey] = result switch
                {
                    { NoPremium: not null } =>
                        "That upload has no Premium audio, so it was not measured against the mix. The swap below starts the track over, and asks you about the audio there.",
                    { PausedFor: not null } => $"{result.Error}. Nothing was swapped.",
                    _ => $"The new file could not be downloaded: {result.Error}",
                };
                log?.LogWarning(
                    "Swap of {Track}: {Url} could not be downloaded: {Error}",
                    trackKey,
                    url,
                    result.Error
                );
                DeleteFolder(newTrackKey);

                return null;
            }

            log?.LogInformation("Swap of {Track}: downloaded {Url} to {File}", trackKey, url, file);
            _phases[trackKey] = SwapPhase.Measuring;
            Changed?.Invoke(trackKey);

            if (
                await decoder.DecodeAsync(mixPath, ct) is not { } mix
                || await decoder.DecodeAsync(file, ct) is not { } source
                || mix.SampleRate != source.SampleRate
            )
            {
                _problems[trackKey] = "The two files could not be read at the same sample rate.";
                log?.LogWarning(
                    "Swap of {Track}: the two files could not be read at one sample rate",
                    trackKey
                );
                DeleteFolder(newTrackKey);

                return null;
            }

            var reading = await Task.Run(
                () =>
                    OffsetMeasurer.Measure(
                        SourceOffsetPass.Mono(mix),
                        SourceOffsetPass.Mono(source),
                        mix.SampleRate,
                        ct,
                        (done, total) => ReportProgress(trackKey, done, total)
                    ),
                ct
            );

            ct.ThrowIfCancellationRequested();

            return Hold(
                trackKey,
                newTrackKey,
                url,
                file,
                mixPath,
                reading,
                source,
                WavePeaks.OfDecoded(source, PeakColumns)
            );
        }
        catch (OperationCanceledException)
        {
            // Discarded: the folder goes unless a newer run has taken the track over.
            if (!_runs.TryGetValue(trackKey, out var current) || current == run)
                DeleteFolder(newTrackKey);

            return null;
        }
        catch (Exception ex)
        {
            // Nobody awaits a run that outlived its page, so a failure is shown, not thrown.
            _problems[trackKey] = $"The new file could not be measured: {ex.Message}";
            log?.LogError(ex, "Swap of {Track}: measuring {Url} failed", trackKey, url);
            DeleteFolder(newTrackKey);

            return null;
        }
        finally
        {
            Finish(trackKey, run);
        }
    }

    private readonly ConcurrentDictionary<string, long> _reported = new(StringComparer.Ordinal);

    /// <summary>Keeps the progress and tells the page, at most twice a second: a window takes about a second.</summary>
    private void ReportProgress(string trackKey, int done, int total)
    {
        _progress[trackKey] = (done, total);

        var now = Environment.TickCount64;

        if (now - _reported.GetValueOrDefault(trackKey) < 500)
            return;

        _reported[trackKey] = now;
        Changed?.Invoke(trackKey);
    }

    /// <summary>Ends a run's claim on the track, unless a newer run already holds it.</summary>
    private void Finish(string trackKey, CancellationTokenSource run)
    {
        if (_runs.TryGetValue(trackKey, out var current) && current != run)
            return;

        _runs.TryRemove(new KeyValuePair<string, CancellationTokenSource>(trackKey, run));
        _measuring.TryRemove(trackKey, out _);
        _phases.TryRemove(trackKey, out _);
        _progress.TryRemove(trackKey, out _);
        run.Dispose();
        Changed?.Invoke(trackKey);
    }

    /// <summary>Logs what the user answered the held offer with.</summary>
    public void Answered(string trackKey, string answer) =>
        log?.LogInformation(
            "Swap of {Track}: {Answer} ({Url})",
            trackKey,
            answer,
            Of(trackKey)?.Url ?? MeasuringUrl(trackKey)
        );

    /// <summary>Rule 13 of ADR 0111 as amended: the known speed changes, only now that the user asked.</summary>
    public Task<SwapOffer?> RetryAtKnownSpeedsAsync(string trackKey)
    {
        if (Of(trackKey) is not { CanRetryAtKnownSpeeds: true } offer)
            return Task.FromResult<SwapOffer?>(null);

        var run = new CancellationTokenSource();
        _runs[trackKey] = run;

        return Task.Run(() => RetryAsync(trackKey, offer, run));
    }

    private async Task<SwapOffer?> RetryAsync(
        string trackKey,
        SwapOffer offer,
        CancellationTokenSource run
    )
    {
        var ct = run.Token;

        _measuring[trackKey] = offer.Url;
        _phases[trackKey] = SwapPhase.Measuring;
        log?.LogInformation("Swap of {Track}: trying the known speed changes", trackKey);
        Changed?.Invoke(trackKey);

        try
        {
            if (
                await decoder.DecodeAsync(offer.MixPath, ct) is not { } mix
                || await decoder.DecodeAsync(offer.NewFilePath, ct) is not { } source
                || mix.SampleRate != source.SampleRate
            )
                return offer;

            var reading = await Task.Run(
                () =>
                    OffsetMeasurer.MeasureAtKnownSpeeds(
                        SourceOffsetPass.Mono(mix),
                        SourceOffsetPass.Mono(source),
                        mix.SampleRate,
                        ct
                    ) ?? offer.Reading with { SpeedsTried = true },
                ct
            );

            return Hold(
                trackKey,
                offer.NewTrackKey,
                offer.Url,
                offer.NewFilePath,
                offer.MixPath,
                reading,
                source,
                offer.Peaks
            );
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            Finish(trackKey, run);
        }
    }

    /// <summary>Stops a measurement under way, forgets the offer and deletes the file it downloaded.</summary>
    public void Discard(string trackKey)
    {
        _problems.TryRemove(trackKey, out _);

        if (_runs.TryRemove(trackKey, out var run))
        {
            try
            {
                run.Cancel();
            }
            catch (ObjectDisposedException) { }

            _measuring.TryRemove(trackKey, out _);
            _phases.TryRemove(trackKey, out _);
            _progress.TryRemove(trackKey, out _);
        }

        if (_offers.TryRemove(trackKey, out var offer))
            DeleteFolder(offer.NewTrackKey);

        Changed?.Invoke(trackKey);
    }

    private SwapOffer Hold(
        string trackKey,
        string newTrackKey,
        string url,
        string file,
        string mixPath,
        OffsetReading reading,
        DecodedAudio source,
        WavePeaks peaks
    )
    {
        var sourceSeconds = (double)source.Frames / source.SampleRate;

        var main = MainOffsetOf(reading);
        var offer = new SwapOffer(
            trackKey,
            newTrackKey,
            url,
            file,
            mixPath,
            reading,
            PlanFor(trackKey, reading, sourceSeconds),
            peaks,
            clock.GetUtcNow()
        )
        {
            Frames = source.Frames,
            MainOffset = main,
            MainOffsetPlan = main is { } offset
                ? PlanFor(
                    trackKey,
                    reading with
                    {
                        Verdict = OffsetVerdict.Aligned,
                        Offset = offset,
                        Runs = [new OffsetRun(0, sourceSeconds, offset)],
                    },
                    sourceSeconds
                )
                : null,
        };

        _offers[trackKey] = offer;
        log?.LogInformation(
            "Swap of {Track}: read {Verdict} at offset {Offset} samples, {Carry}",
            trackKey,
            reading.Verdict,
            reading.Offset,
            offer.CanCarry ? "something to carry" : "nothing to carry"
        );

        return offer;
    }

    /// <summary>The offset an edit's runs spend the longest on, in samples; null for any other reading.</summary>
    private static int? MainOffsetOf(OffsetReading reading) =>
        reading is { Verdict: OffsetVerdict.Edit, Runs.Count: > 0 }
            ? reading
                .Runs.GroupBy(run => run.Offset)
                .MaxBy(group => group.Sum(run => run.To - run.From))
                ?.Key
            : null;

    /// <summary>The carry of the first stem of the track that holds a warp the user saved.</summary>
    private CarryPlan? PlanFor(string trackKey, OffsetReading reading, double sourceSeconds)
    {
        foreach (var path in StemsOf(trackKey))
        {
            if (
                warps.Read(path) is
                { Owner: WarpOwner.Yours yours, Sidecar: { IsDefaultClipSaved: true } sidecar }
            )
                return SwapCarry.Plan(reading, sidecar, yours.SavedOver?.AutoWarp, sourceSeconds);
        }

        return null;
    }

    /// <summary>The track's staged stems, then its library files: where the user's saved warp can sit.</summary>
    public IEnumerable<string> StemsOf(string trackKey)
    {
        // After an earlier swap the stems' tags name the swapped upload, not the playlist's key (#268).
        IReadOnlyList<string> keys = instructions?.CutFromKeys(trackKey) ?? [trackKey];

        return keys.SelectMany(key =>
                staged.Of(key).Select(file => file.Path).Concat(library?.Of(key) ?? [])
            )
            .Where(File.Exists);
    }

    private void DeleteFolder(string newTrackKey)
    {
        try
        {
            var folder = Path.Combine(paths.SwapCandidatesFolder, newTrackKey);

            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
