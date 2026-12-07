using Crateside.Core.Library;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Samples;
using Crateside.Core.Tracks;

namespace Crateside.Api;

public interface ITrackRenameRequests
{
    RenameApiOutcome Request(TrackRow row, RenameRequest request, bool dryRun);
}

/// <summary>
/// Renames a track for the API through <see cref="TrackRename"/>, the song page's path (#212, ADR
/// 0099), and records who asked. A name equal to the derived one reverts, as it does on the page.
/// </summary>
public sealed class TrackRenameRequests(TrackRename rename, ActionLog actions)
    : ITrackRenameRequests
{
    public RenameApiOutcome Request(TrackRow row, RenameRequest request, bool dryRun)
    {
        if (request is not { RequestedBy: { } by } || string.IsNullOrWhiteSpace(by))
            return new RenameApiOutcome.Refused(
                StatusCodes.Status400BadRequest,
                "requestedBy is required: name who is asking, such as \"agent: coordination\""
            );

        var name = request.Name?.Trim() ?? string.Empty;

        if (!StemFileName.IsUsable(name))
            return new RenameApiOutcome.Refused(
                StatusCodes.Status400BadRequest,
                @"name cannot be blank or contain \ / : * ? "" < > |."
            );

        var revert = row.DerivedTitle is { } derived && name == derived;
        var plan = rename.PlanFor(row.TrackKey, name);

        // The row counts files awaiting the name; a plan that finds none of them has not looked
        // where they are, and saying "renamed 0" is not a success (#212).
        if (!revert && plan is { Refusal: null, Renaming.Count: 0 } && row.AwaitingRename > 0)
            plan = plan with
            {
                Refusal =
                    $"The track has {row.AwaitingRename} files awaiting this name, but the rename "
                    + "found none of them.",
            };

        if (dryRun)
            return new RenameApiOutcome.Done(Result(row, name, plan, dryRun: true));

        if (plan.Refusal is { } why)
            return new RenameApiOutcome.Refused(StatusCodes.Status409Conflict, why);

        var outcome = revert
            ? rename.Revert(row.TrackKey, row.DerivedTitle!)
            : rename.Apply(row.TrackKey, name);

        if (!outcome.Succeeded)
            return new RenameApiOutcome.Refused(
                StatusCodes.Status409Conflict,
                outcome.Problem ?? "The rename did not happen."
            );

        actions.Record(
            row.TrackKey,
            revert ? UserActionKind.RenameReverted : UserActionKind.Renamed,
            revert ? row.DerivedTitle : name,
            by: by.Trim()
        );

        return new RenameApiOutcome.Done(
            Result(row, outcome.Name ?? name, plan, dryRun: false) with
            {
                Renamed = outcome.Renamed,
                Note = outcome.Note,
            }
        );
    }

    private static RenameResult Result(TrackRow row, string name, RenamePlan plan, bool dryRun) =>
        new()
        {
            VideoId = !dryRun && !row.HasUpload ? SourcelessSongs.KeyNamed(name) : row.TrackKey,
            DryRun = dryRun,
            Name = name,
            Scope = row.RenameScope,
            Detail = row.RenameDetail,
            Possible = plan.IsPossible,
            Refusal = plan.Refusal,
            Renaming = plan.Renaming,
            Sets = plan.Sets,
        };
}

public abstract record RenameApiOutcome
{
    private RenameApiOutcome() { }

    public sealed record Done(RenameResult Result) : RenameApiOutcome;

    public sealed record Refused(int Status, string Why) : RenameApiOutcome;
}

public sealed record RenameRequest
{
    /// <summary>The new <c>Artist - Title</c>, as typed into the song page's rename box.</summary>
    public string? Name { get; init; }

    /// <summary>Who is asking, as free text: <c>agent: coordination</c>, <c>maintainer</c>.</summary>
    public string? RequestedBy { get; init; }
}

/// <summary>What a rename did, or with <c>dryRun</c> what it would do.</summary>
public sealed record RenameResult
{
    /// <summary>The track's key now; a song with no upload is keyed by its name, so a rename moves it.</summary>
    public required string VideoId { get; init; }

    public required bool DryRun { get; init; }

    /// <summary>The name as stored: trimmed.</summary>
    public required string Name { get; init; }

    /// <summary>What the song page's rename button says it touches.</summary>
    public required string Scope { get; init; }

    /// <summary>The sentence the song page shows beside the button.</summary>
    public required string Detail { get; init; }

    /// <summary>Whether the rename can happen now; false carries <see cref="Refusal"/>.</summary>
    public required bool Possible { get; init; }

    public string? Refusal { get; init; }

    /// <summary>The files that change name.</summary>
    public required IReadOnlyList<string> Renaming { get; init; }

    /// <summary>The user's Ableton sets that use those files, relinked by a real rename.</summary>
    public required IReadOnlyList<string> Sets { get; init; }

    /// <summary>How many files were renamed; 0 for a dry run.</summary>
    public int Renamed { get; init; }

    /// <summary>What did not follow the files, such as warp markers or tags.</summary>
    public string? Note { get; init; }
}
