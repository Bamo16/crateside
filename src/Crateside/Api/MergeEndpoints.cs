using System.ComponentModel;
using Crateside.Core.Merging;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Tracks;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Crateside.Api;

/// <summary>The merged instrumental's plan and write, as the song page's merge panel does them (ADR 0125).</summary>
internal static class MergeEndpoints
{
    private static readonly TimeSpan Freshness = TimeSpan.FromSeconds(30);

    public static void MapMerge(this RouteGroupBuilder tracks)
    {
        tracks
            .MapGet("/{trackKey}/merge", PlanAsync)
            .WithName("PlanInstrumentalMerge")
            .WithSummary(
                "Plan the merged instrumental: the vocal-silent stretches, the gain, and the flagged stretches that need a choice. Writes the player's previews, nothing in the library."
            );
        tracks
            .MapPost("/{trackKey}/merge", WriteAsync)
            .WithName("WriteInstrumentalMerge")
            .WithSummary(
                "Write the merged instrumental beside Instrumental - Full with a choice for every flagged stretch, recorded under who asked; replace=true replaces one already there."
            );
    }

    private static async Task<Results<Ok<MergeReview>, NotFound<ProblemDetails>>> PlanAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        TracksService tracks,
        [FromServices] InstrumentalMerging merging,
        CancellationToken ct
    )
    {
        if (await FindAsync(trackKey, tracks, ct) is not { } row)
            return NotKnown(trackKey);

        return TypedResults.Ok(await merging.PlanAsync(row, ct));
    }

    private static async Task<
        Results<Ok<MergeResult>, NotFound<ProblemDetails>, ProblemHttpResult>
    > WriteAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        MergeRequest request,
        TracksService tracks,
        [FromServices] InstrumentalMerging merging,
        CancellationToken ct
    )
    {
        if (request is not { RequestedBy: { } by } || string.IsNullOrWhiteSpace(by))
            return TypedResults.Problem(
                "requestedBy is required: name who is asking, such as \"agent: coordination\"",
                statusCode: StatusCodes.Status400BadRequest,
                title: "The merge was not written"
            );

        if (await FindAsync(trackKey, tracks, ct) is not { } row)
            return NotKnown(trackKey);

        switch (
            await merging.ApplyAsync(
                row,
                [.. request.Choices.Select(choice => new MergeChoice(choice.Start, choice.Source))],
                request.Replace,
                by.Trim(),
                ct
            )
        )
        {
            case MergeApplied.Written(var path, var warp):
                await tracks.RefreshAsync(ct);

                return TypedResults.Ok(new MergeResult(Path.GetFileName(path), warp));
            case MergeApplied.Refused(var why, var needsConfirm):
                return TypedResults.Problem(
                    why,
                    statusCode: needsConfirm
                        ? StatusCodes.Status409Conflict
                        : StatusCodes.Status400BadRequest,
                    title: "The merge was not written"
                );
            default:
                throw new InvalidOperationException();
        }
    }

    private static async Task<TrackRow?> FindAsync(
        string trackKey,
        TracksService tracks,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        return tracks.Current?.Rows.FirstOrDefault(row =>
            row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
        );
    }

    private static NotFound<ProblemDetails> NotKnown(string trackKey) =>
        TypedResults.NotFound(
            new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = $"crateside has no track for {trackKey}",
            }
        );
}

public sealed record MergeRequest
{
    /// <summary>One answer per flagged stretch, named by its <c>start</c> in seconds as the plan gives it.</summary>
    public IReadOnlyList<MergeChoiceRequest> Choices { get; init; } = [];

    /// <summary>Replace a merged file that is there already, which goes to the recycle bin.</summary>
    public bool Replace { get; init; }

    /// <summary>Who is asking, as free text: <c>agent: coordination</c>, <c>maintainer</c>.</summary>
    public string? RequestedBy { get; init; }
}

/// <param name="Source">True to take the source in the stretch, false to keep the instrumental.</param>
public sealed record MergeChoiceRequest(double Start, bool Source);

/// <param name="File">The merged file's name, beside Instrumental - Full.</param>
/// <param name="Warp">What became of its warp.</param>
public sealed record MergeResult(string File, string Warp);
