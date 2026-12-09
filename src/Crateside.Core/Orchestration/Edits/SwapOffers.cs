using System.Collections.Concurrent;
using Crateside.Core.Library;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Staging;
using Crateside.Core.Warps;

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

/// <summary>
/// Downloads a swap's new file and measures it against the current mix before anything is recycled
/// or separated, so nothing is lost and no GPU is spent while the user decides (ADR 0126, rules 1
/// and 2). One offer per track, in memory: a restart asks again.
/// </summary>
public sealed class SwapOffers(
    DownloadRunner downloads,
    IAudioDecoder decoder,
    SourceIndex sources,
    CratesidePaths paths,
    IStagedFiles staged,
    StemWarpReader warps,
    TimeProvider clock,
    ILibraryFiles? library = null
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

    /// <summary>Raised with the track's key when a measurement starts and when it ends.</summary>
    public event Action<string>? Changed;

    public SwapOffer? Of(string trackKey) => _offers.GetValueOrDefault(trackKey);

    /// <summary>The new URL being downloaded and measured for the track, or null.</summary>
    public string? MeasuringUrl(string trackKey) => _measuring.GetValueOrDefault(trackKey);

    /// <summary>Why the last measurement could not be made, for the page.</summary>
    public string? ProblemOf(string trackKey) => _problems.GetValueOrDefault(trackKey);

    /// <summary>
    /// Downloads the new file and measures it. Null when the swap cannot be measured (the current
    /// mix is not on disk, the download failed): the swap is then the ordinary one.
    /// </summary>
    public async Task<SwapOffer?> MeasureAsync(
        string trackKey,
        string newTrackKey,
        string url,
        CancellationToken ct
    )
    {
        Discard(trackKey);
        _problems.TryRemove(trackKey, out _);

        if (sources.PathOf(trackKey) is not { } mixPath)
        {
            _problems[trackKey] =
                "The current mix is not on disk, so the new file cannot be measured against it.";

            return null;
        }

        _measuring[trackKey] = url;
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
                _problems[trackKey] = $"The new file could not be downloaded: {result.Error}";
                DeleteFolder(newTrackKey);

                return null;
            }

            if (
                await decoder.DecodeAsync(mixPath, ct) is not { } mix
                || await decoder.DecodeAsync(file, ct) is not { } source
                || mix.SampleRate != source.SampleRate
            )
            {
                _problems[trackKey] = "The two files could not be read at the same sample rate.";
                DeleteFolder(newTrackKey);

                return null;
            }

            var reading = await Task.Run(
                () =>
                    OffsetMeasurer.Measure(
                        SourceOffsetPass.Mono(mix),
                        SourceOffsetPass.Mono(source),
                        mix.SampleRate,
                        ct
                    ),
                ct
            );

            return Hold(
                trackKey,
                newTrackKey,
                url,
                file,
                mixPath,
                reading,
                (double)source.Frames / source.SampleRate,
                WavePeaks.OfDecoded(source, PeakColumns)
            );
        }
        finally
        {
            _measuring.TryRemove(trackKey, out _);
            Changed?.Invoke(trackKey);
        }
    }

    /// <summary>Rule 13 of ADR 0111 as amended: the known speed changes, only now that the user asked.</summary>
    public async Task<SwapOffer?> RetryAtKnownSpeedsAsync(string trackKey, CancellationToken ct)
    {
        if (Of(trackKey) is not { CanRetryAtKnownSpeeds: true } offer)
            return null;

        _measuring[trackKey] = offer.Url;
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
                (double)source.Frames / source.SampleRate,
                offer.Peaks
            );
        }
        finally
        {
            _measuring.TryRemove(trackKey, out _);
            Changed?.Invoke(trackKey);
        }
    }

    /// <summary>Forgets the offer and deletes the file it downloaded.</summary>
    public void Discard(string trackKey)
    {
        _problems.TryRemove(trackKey, out _);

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
        double sourceSeconds,
        WavePeaks peaks
    )
    {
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
        );

        _offers[trackKey] = offer;

        return offer;
    }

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
    public IEnumerable<string> StemsOf(string trackKey) =>
        staged
            .Of(trackKey)
            .Select(file => file.Path)
            .Concat(library?.Of(trackKey) ?? [])
            .Where(File.Exists);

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
