using System.Text.Json.Serialization;
using Crateside.Core.Imports;
using Crateside.Core.Ledger;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Edits;

/// <summary>
/// Puts a track into the work lists without the playlist (ADR 0010).
/// </summary>
public sealed class TrackAdd(
    LedgerStore store,
    TrackInstructionStore instructions,
    SourceProbe probe,
    ResolvedNameStore names,
    RecipeStore? recipes = null
)
{
    /// <summary>Whether the form has to say that a track added now waits.</summary>
    public bool DownloadsPaused => probe.IsPaused;

    /// <summary>What adding this track would do, or why it cannot be done.</summary>
    public AddTrackPlan PlanFor(string? url, IReadOnlyList<TrackRowFacts> known) =>
        PlanFor(url, known, store.Read());

    private static AddTrackPlan PlanFor(
        string? url,
        IReadOnlyList<TrackRowFacts> known,
        KeyLedger ledger
    )
    {
        YouTubeUrl.TryGetVideoId(url, out var trackKey);

        return trackKey switch
        {
            null => new AddTrackPlan
            {
                Refusal = "That is not a YouTube video ID or URL crateside can read.",
            },
            // A library-only row means the files are here and nothing ever judged them, which is
            // the one case where adding an upload crateside "has" is the point rather than a
            // duplicate. Separation skips it: the inventory already satisfies the plan.
            _ when Holder(known, trackKey) is { IsLibraryOnly: true, HasVerdict: false } holder
                    && !IsAddedSource(holder, trackKey) => new AddTrackPlan
            {
                TrackKey = trackKey,
                Song = ledger.SongFor(trackKey),
                JudgesWhatIsHere = true,
            },
            _ when Holder(known, trackKey) is not null => new AddTrackPlan
            {
                Refusal = "crateside already has that upload.",
            },
            _ => new AddTrackPlan { TrackKey = trackKey, Song = ledger.SongFor(trackKey) },
        };
    }

    private static TrackRowFacts? Holder(IReadOnlyList<TrackRowFacts> known, string trackKey) =>
        known.FirstOrDefault(track => track.Uploads.Contains(trackKey, StringComparer.Ordinal));

    /// <summary>
    /// Whether this upload is one the row merely carries, and so must never be judged as a track
    /// of its own (ADR 0019).
    /// </summary>
    private static bool IsAddedSource(TrackRowFacts holder, string trackKey) =>
        holder.Plan.AddedSources.Any(source =>
            source.TrackKey.Equals(trackKey, StringComparison.Ordinal)
        );

    /// <summary>
    /// Queues every library upload nothing ever judged, to be judged in the weekly spend-down and
    /// never cut (#47, ADR 0063). Their audio is taken as it comes: the library already uses those files.
    /// </summary>
    public int QueueUnjudged(IReadOnlyList<TrackRowFacts> known)
    {
        var unjudged = known
            .Where(track => track is { IsLibraryOnly: true, HasVerdict: false, HasUpload: true })
            .Select(track => track.TrackKey)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (var trackKey in unjudged)
        {
            instructions.AddByUrl(trackKey);
            instructions.AcceptUpload(trackKey, trackKey);
            instructions.MarkBackfill(trackKey);
        }

        return unjudged.Length;
    }

    /// <summary>
    /// Records the track, having said what its audio is first so a poor upload is the user's to
    /// accept (ADR 0019).
    /// </summary>
    public async Task<AddTrackOutcome> ApplyAsync(
        string? url,
        IReadOnlyList<TrackRowFacts> known,
        bool anyway = false,
        CancellationToken ct = default
    )
    {
        var plan = PlanFor(url, known, store.Read());

        if (plan.Refusal is { } refusal)
            return new AddTrackOutcome { Problem = refusal };

        var probed = await probe.ReadForAddAsync(
            $"https://music.youtube.com/watch?v={plan.TrackKey}",
            ct
        );

        if (!probed.IsReadable)
            return new AddTrackOutcome { Problem = probed.Problem, BeganPause = probed.BeganPause };

        // While paused the track is added without asking; it parks later if the upload falls short.
        var takes = probed.FallsShort && !probe.IsPaused;

        if (takes && !anyway)
            return new AddTrackOutcome { Shortfall = probed };

        instructions.AddByUrl(plan.TrackKey!);

        if (takes)
            instructions.AcceptUpload(plan.TrackKey!, plan.TrackKey!);

        if (recipes?.Default is { } recipe and not Recipe.Standard)
            instructions.SetPlan(plan.TrackKey!, Recipes.PlanOf(recipe));

        // The probe already resolved the name, so keeping it is what stops a pasted row reading
        // as its own video ID until the name worker gets round to asking the same question.
        if (probed is { Title: { Length: > 0 } title })
            names.Save(
                plan.TrackKey!,
                new ResolvedName
                {
                    DisplayTitle = title,
                    BaseName = probed.BaseName is { Length: > 0 } file ? file : title,
                }
            );

        return new AddTrackOutcome { TrackKey = plan.TrackKey, Title = probed.Title };
    }
}

/// <summary>What adding a track would do. Read before it happens, to say so on screen.</summary>
public sealed record AddTrackPlan
{
    [JsonPropertyName("videoId")]
    public string? TrackKey { get; init; }

    /// <summary>What the ledger already calls this video, when it has seen it.</summary>
    public string? Song { get; init; }

    public string? Refusal { get; init; }

    /// <summary>
    /// Adding this buys a verdict for files the library already holds, not a separation.
    /// </summary>
    public bool JudgesWhatIsHere { get; init; }

    public bool IsPossible => Refusal is null && TrackKey is not null;
}

/// <summary>What adding a track actually did.</summary>
public sealed record AddTrackOutcome
{
    /// <summary>This add found the session bad and began the download pause; a second goes through.</summary>
    public bool BeganPause { get; init; }

    [JsonPropertyName("videoId")]
    public string? TrackKey { get; init; }

    public string? Title { get; init; }

    /// <summary>What the upload offers, when that is why nothing was added.</summary>
    public ProbedSource? Shortfall { get; init; }

    public string? Problem { get; init; }

    public bool Succeeded => Problem is null && Shortfall is null;
}
