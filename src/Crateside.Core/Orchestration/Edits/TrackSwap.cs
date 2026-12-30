using System.Text.Json.Serialization;
using Crateside.Core.Ableton;
using Crateside.Core.Art;
using Crateside.Core.Ledger;
using Crateside.Core.Library;
using Crateside.Core.MusicBrainz;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Samples;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Staging;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Edits;

/// <summary>
/// Points a track at a better upload of the same song, and puts it back through separation.
/// </summary>
public sealed class TrackSwap(
    LedgerStore store,
    TrackInstructionStore instructions,
    WorkingSet workingSet,
    IStagedFiles staged,
    TimeProvider time,
    DeletionLog? deletions = null,
    CoverArt? covers = null,
    ResolvedNameStore? names = null,
    ILibraryFiles? library = null,
    ISetLinks? setLinks = null,
    ReleaseFillStore? fills = null,
    KeptWarps? keptWarps = null,
    SwapCarryStore? carries = null,
    SwapOffers? offers = null
)
{
    private readonly DeletionLog _deletions = deletions ?? DeletionLog.None;

    /// <summary>What swapping this track's source would do, or why it cannot be done.</summary>
    public SwapPlan PlanFor(string trackKey, string? url) => PlanFor(trackKey, url, store.Read());

    private SwapPlan PlanFor(string trackKey, string? url, KeyLedger ledger)
    {
        YouTubeUrl.TryGetVideoId(url, out var newTrackKey);

        return (newTrackKey, ledger.TryGetLatestByTrackKey(trackKey, out _)) switch
        {
            (null, _) => Impossible("That is not a YouTube video ID or URL crateside can read."),
            (var id, _) when id.Equals(trackKey, StringComparison.Ordinal) => Impossible(
                "That is already this track's source."
            ),
            (_, var judged) => new SwapPlan
            {
                NewTrackKey = newTrackKey,
                Url = $"https://music.youtube.com/watch?v={newTrackKey}",
                Removing = [.. CutFrom(trackKey).SelectMany(key => staged.Of(key))],
                LibraryFiles = LibraryFilesOf(trackKey),
                Sets = SetsUsing(LibraryFilesOf(trackKey)),
                CarriesVerdict = judged,
            },
        };
    }

    /// <summary>
    /// Records the new video as this song — first, or its stems resolve to nothing — then
    /// records the URL, throws away the old audio, and reopens separation.
    /// </summary>
    /// <param name="atMainOffset">Carry as if the whole file sat on the offset most of it does, for an edit the user knows is the same cut (#268).</param>
    public SwapOutcome Apply(
        string trackKey,
        string url,
        bool carry = false,
        bool atMainOffset = false
    )
    {
        var ledger = store.Read();
        var plan = PlanFor(trackKey, url, ledger);

        if (plan.Refusal is { } refusal)
            return new SwapOutcome { Problem = refusal };

        if (Restate(trackKey, plan.Url!, ledger) is { } failure)
            return new SwapOutcome { Problem = failure };

        instructions.SetSourceUrl(trackKey, plan.Url);

        // Listed by the plan, before the new URL replaced the one an earlier swap's stems are tagged with.
        IEnumerable<string> old =
        [
            .. plan.Removing.Select(stem => stem.Path),
            .. plan.LibraryFiles,
        ];

        // The user's warp is kept, moved onto the new file, before the old stems go (ADR 0126, rule 5).
        if (carry && offers?.Of(trackKey) is { } offer)
        {
            if (atMainOffset && offer.MainOffsetPlan is { CarriesAnything: true } forced)
                Carry(offer, plan, forced, old);
            else if (!atMainOffset && offer.CanCarry)
                Carry(offer, plan, offer.Plan!, old);
        }

        offers?.Discard(trackKey);

        var removed = 0;

        foreach (var stem in plan.Removing)
        {
            try
            {
                _deletions.Recycle(stem.Path, "superseded by a source swap");
                RecycleBin.Remove(StemFileName.AnalysisFor(stem.Path));

                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new SwapOutcome
                {
                    NewTrackKey = plan.NewTrackKey,
                    Removed = removed,
                    Problem =
                        $"{stem.FileName} could not be removed — it is probably open in Ableton. "
                        + "Close it and press again.",
                };
            }
        }

        foreach (var path in plan.LibraryFiles)
        {
            try
            {
                _deletions.Recycle(path, "superseded by a source swap");
                RecycleBin.Remove(StemFileName.AnalysisFor(path));

                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new SwapOutcome
                {
                    NewTrackKey = plan.NewTrackKey,
                    Removed = removed,
                    Problem =
                        $"{Path.GetFileName(path)} could not be removed — it is probably open in "
                        + "Ableton. Close it and press again.",
                };
            }
        }

        // The retained download is the old upload, and separation prefers it over the URL.
        workingSet.Discard(trackKey, _deletions, "superseded by a source swap");

        // The cover and the resolved name belong to the old upload; both are fetched again from the new one.
        covers?.Forget(trackKey);
        names?.Forget(trackKey);
        fills?.Forget(trackKey);

        instructions.RequestCut(trackKey, time.GetUtcNow());

        return new SwapOutcome { NewTrackKey = plan.NewTrackKey, Removed = removed };
    }

    /// <summary>
    /// The old file's analysis at the new file's length: a warp is only lent to a stem as long as the
    /// one it was saved on, and another upload of a mix rarely is (#268).
    /// </summary>
    private static AbleKit.Analysis.AudioAnalysis OfLength(
        AbleKit.Analysis.AudioAnalysis audio,
        int? frames
    ) =>
        frames is { } length && audio.HeadTable.Count > 0
            ? audio with
            {
                HeadTable = [.. audio.HeadTable.SkipLast(1), length],
            }
            : audio;

    /// <summary>
    /// Moves the saved warp onto the new file's timeline and keeps it under the new upload, where the
    /// handoff lends it to the new stems; a clip start alone waits for the new auto warp (ADR 0126).
    /// </summary>
    private void Carry(SwapOffer offer, SwapPlan plan, CarryPlan carry, IEnumerable<string> old)
    {
        var newKey = plan.NewTrackKey!;
        List<string> notes = [.. carry.NotCarried.Select(item => $"{item.What}: {item.Why}")];

        if (carry.WhyNot is { } why)
            notes.Add(why);

        double? beat = null;

        if (carry.Kind is CarryKind.HandWarp && keptWarps is not null)
        {
            var kept = false;

            foreach (var path in old.Where(File.Exists))
                kept |= keptWarps.KeepOnto(
                    path,
                    newKey,
                    file =>
                    {
                        var warp = file.Warp with { Markers = carry.Markers };

                        beat = carry.ClipStartSeconds is { } seconds
                            ? SwapCarry.SnapToBar(warp, seconds)
                            : null;

                        return file with
                        {
                            Audio = OfLength(file.Audio, offer.Frames),
                            Warp = warp,
                            Clip = file.Clip with
                            {
                                LoopStart = beat ?? 0,
                                HiddenLoopStart = beat ?? 0,
                                SampleOffset = 0,
                            },
                        };
                    }
                );

            if (kept && beat is null)
                notes.Add(SwapCarryStore.ClipStartUnset);
        }

        carries?.Save(
            newKey,
            new CarriedSwap(
                offer.TrackKey,
                carry.Kind,
                carry.ClipStartSeconds,
                // Markers that could not be carried leave the clip start, which waits the same way.
                ClipStartPending: carry.Kind is not CarryKind.HandWarp
                    && carry.ClipStartSeconds is not null,
                beat,
                notes,
                time.GetUtcNow()
            )
        );
    }

    /// <summary>
    /// Records that the new video is this song, or says why it could not; skipped with no verdict
    /// to carry across (ADR 0016).
    /// </summary>
    private string? Restate(string trackKey, string url, KeyLedger ledger) =>
        ledger.HasRunFor(trackKey) ? store.Restate(trackKey, url).Refusal : null;

    /// <summary>The uploads the track's stems were cut from: after an earlier swap their tags name the swapped upload, not the playlist's key (#268).</summary>
    private IReadOnlyList<string> CutFrom(string trackKey) => instructions.CutFromKeys(trackKey);

    private IReadOnlyList<string> LibraryFilesOf(string trackKey) =>
        [.. CutFrom(trackKey).SelectMany(key => library?.Of(key) ?? [])];

    private IReadOnlyList<string> SetsUsing(IReadOnlyList<string> files) =>
        files is [] || setLinks is null ? [] : setLinks.Using([.. files]);

    private static SwapPlan Impossible(string refusal) =>
        new() { Removing = [], Refusal = refusal };
}

/// <summary>What a swap would do. Read before it happens, to say so on screen.</summary>
public sealed record SwapPlan
{
    private const string CarriedDetail =
        "The ledger records the new video as this song, so the key and BPM carry across and nothing "
        + "is judged again. Separation downloads the replacement and runs from it.";

    private const string FreshDetail =
        "Nothing has been judged for this track yet, so there is nothing to carry across. The "
        + "downloaded audio is thrown away and the track starts again from the new upload.";

    /// <summary>The video the track would be cut from, or null when the URL was unreadable.</summary>
    [JsonPropertyName("newVideoId")]
    public string? NewTrackKey { get; init; }

    /// <summary>The canonical watch URL for <see cref="NewTrackKey"/>.</summary>
    public string? Url { get; init; }

    /// <summary>The staged files that would go: they came from the upload being replaced.</summary>
    public required IReadOnlyList<StagedFile> Removing { get; init; }

    /// <summary>The library files of the old upload, which go to the Recycle Bin (ADR 0103).</summary>
    public IReadOnlyList<string> LibraryFiles { get; init; } = [];

    /// <summary>The Live sets that use those library files, named in the confirmation.</summary>
    public IReadOnlyList<string> Sets { get; init; } = [];

    /// <summary>Whether there is a verdict to carry across to the new upload.</summary>
    public bool CarriesVerdict { get; init; }

    /// <summary>Why this cannot happen, or null when it can.</summary>
    public string? Refusal { get; init; }

    public bool IsPossible => Refusal is null;

    /// <summary>The sentence beside the button, saying what pressing it costs.</summary>
    public string Detail => DetailFor(CarriesVerdict);

    /// <summary>The same sentence for a row with no URL typed yet, which has no plan to ask.</summary>
    public static string DetailFor(bool carriesVerdict) =>
        carriesVerdict ? CarriedDetail : FreshDetail;
}

/// <summary>What a swap actually did.</summary>
public sealed record SwapOutcome
{
    [JsonPropertyName("newVideoId")]
    public string? NewTrackKey { get; init; }

    /// <summary>Staged files removed.</summary>
    public int Removed { get; init; }

    /// <summary>What went wrong, or null when nothing did.</summary>
    public string? Problem { get; init; }

    public bool Succeeded => Problem is null;
}
