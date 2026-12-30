using System.Diagnostics;
using System.Text.Json.Serialization;
using Crateside.Components;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Tracks;

namespace Crateside.Api;

public interface IPageRequests
{
    PageRequestOutcome Seen(TrackRow row, PageSeenRequest request);

    Task<PageRequestOutcome> RelateAsync(
        TrackRow row,
        RelatedPageRequest request,
        CancellationToken ct
    );

    Task<PageRequestOutcome> OwnRecordingAsync(
        TrackRow row,
        PageSeenRequest request,
        CancellationToken ct
    );

    Task<PageRequestOutcome> UnrelateAsync(
        TrackRow row,
        PageSeenRequest request,
        CancellationToken ct
    );
}

/// <summary>Takes what is said about a track's pages over the API, and records who said it (ADR 0132).</summary>
public sealed class PageRequests(
    LedgerStore ledger,
    PageChoices choices,
    StageSignals signals,
    ActionLog actions,
    TimeProvider time
) : IPageRequests
{
    public PageRequestOutcome Seen(TrackRow row, PageSeenRequest request)
    {
        if (Refusal(row, request.RequestedBy, request.Url, request.FromThePage) is { } refused)
            return refused;

        ledger.MarkSeen(row.TrackKey, request.Url!, time.GetUtcNow());
        Record(row, UserActionKind.PageSeen, request.Url!, request.RequestedBy);

        return Recorded(row, request.Url!, "Seen as it stands now.");
    }

    public async Task<PageRequestOutcome> RelateAsync(
        TrackRow row,
        RelatedPageRequest request,
        CancellationToken ct
    )
    {
        if (Refusal(row, request.RequestedBy, request.Url, request.FromThePage) is { } refused)
            return refused;

        if (request.Relation is not { } relation || !Enum.IsDefined(relation))
            return Bad("relation is required: sample, interpolation, speed-up or other");

        if (request.Shift is not (>= -11 and <= 11))
            return Bad("shift is required: -11 to 11 semitones");

        var outcome = await choices.RelateAsync(
            BarJudging.OrderFor(row),
            request.Url!,
            relation,
            request.Shift.Value,
            ct
        );

        return Ruled(row, outcome, UserActionKind.PageRelated, request.Url!, request.RequestedBy);
    }

    public async Task<PageRequestOutcome> OwnRecordingAsync(
        TrackRow row,
        PageSeenRequest request,
        CancellationToken ct
    )
    {
        if (Refusal(row, request.RequestedBy, request.Url, request.FromThePage) is { } refused)
            return refused;

        if (!IsProposed(row.TrackKey, request.Url!))
            return new PageRequestOutcome.Refused(
                StatusCodes.Status409Conflict,
                "That page is not proposed as a related recording."
            );

        var outcome = await choices.OwnRecordingAsync(BarJudging.OrderFor(row), request.Url!, ct);

        return Ruled(
            row,
            outcome,
            UserActionKind.PageOwnRecording,
            request.Url!,
            request.RequestedBy
        );
    }

    public async Task<PageRequestOutcome> UnrelateAsync(
        TrackRow row,
        PageSeenRequest request,
        CancellationToken ct
    )
    {
        if (Refusal(row, request.RequestedBy, request.Url, request.FromThePage) is { } refused)
            return refused;

        var outcome = await choices.UnrelateAsync(BarJudging.OrderFor(row), request.Url!, ct);

        return Ruled(row, outcome, UserActionKind.PageUnrelated, request.Url!, request.RequestedBy);
    }

    private bool IsProposed(string trackKey, string url) =>
        ledger.Read().TryGetLatestByTrackKey(trackKey, out var run)
        && run.Basis?.Page(url)?.Related is { Confirmed: false };

    private PageRequestOutcome Ruled(
        TrackRow row,
        PageChoiceOutcome outcome,
        UserActionKind kind,
        string url,
        string? by
    )
    {
        if (outcome is PageChoiceOutcome.Refused(var why))
            return new PageRequestOutcome.Refused(StatusCodes.Status409Conflict, why);

        Record(row, kind, url, by);

        if (outcome is PageChoiceOutcome.Ruled)
            signals.Wake(JobStage.Handoff, JobStage.Tagging);

        return Recorded(
            row,
            url,
            outcome switch
            {
                PageChoiceOutcome.Ruled(var summary) => $"The rules ruled again: {summary}.",
                PageChoiceOutcome.Open => "Saved. The rules settle nothing new.",
                PageChoiceOutcome.Kept(var held) =>
                    $"Saved. The {KeyText.Byline(held)} verdict stands; it is not judged again.",
                _ => throw new UnreachableException(),
            }
        );
    }

    private void Record(TrackRow row, UserActionKind kind, string url, string? by) =>
        actions.Record(row.TrackKey, kind, url, by: by?.Trim());

    private static PageRequestOutcome Recorded(TrackRow row, string url, string summary) =>
        new PageRequestOutcome.Recorded(
            new PageRecorded
            {
                VideoId = row.TrackKey,
                Url = url,
                Summary = summary,
            }
        );

    private static PageRequestOutcome.Refused Bad(string why) =>
        new(StatusCodes.Status400BadRequest, why);

    private static PageRequestOutcome.Refused? Refusal(
        TrackRow row,
        string? by,
        string? url,
        bool fromThePage
    )
    {
        if (!fromThePage && string.IsNullOrWhiteSpace(by))
            return Bad(
                "requestedBy is required: name who is asking, such as \"agent: coordination\""
            );

        if (string.IsNullOrWhiteSpace(url))
            return Bad("url is required: the page's address, as the track's basis gives it");

        return row.Verdict?.Basis?.HasPage(url) is true
            ? null
            : new(StatusCodes.Status404NotFound, "That page is not among the verdict's pages.");
    }
}

public abstract record PageRequestOutcome
{
    private PageRequestOutcome() { }

    public sealed record Recorded(PageRecorded Result) : PageRequestOutcome;

    public sealed record Refused(int Status, string Why) : PageRequestOutcome;
}

public sealed record PageSeenRequest
{
    /// <summary>Who is asking, as free text: <c>agent: coordination</c>, <c>maintainer</c>.</summary>
    public string? RequestedBy { get; init; }

    /// <summary>The page's address, as the track's basis gives it.</summary>
    public string? Url { get; init; }

    /// <summary>Set by Track details, whose actions are the user's own and name no one.</summary>
    [JsonIgnore]
    public bool FromThePage { get; init; }
}

public sealed record RelatedPageRequest
{
    /// <summary>Who is asking, as free text: <c>agent: coordination</c>, <c>maintainer</c>.</summary>
    public string? RequestedBy { get; init; }

    /// <summary>The page's address, as the track's basis gives it.</summary>
    public string? Url { get; init; }

    public RecordingRelation? Relation { get; init; }

    /// <summary>Semitones from the page's recording to this one, -11 to 11.</summary>
    public int? Shift { get; init; }

    /// <summary>Set by Track details, whose actions are the user's own and name no one.</summary>
    [JsonIgnore]
    public bool FromThePage { get; init; }
}

public sealed record PageRecorded
{
    public required string VideoId { get; init; }

    public required string Url { get; init; }

    public required string Summary { get; init; }
}
