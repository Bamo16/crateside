using System.Collections.Concurrent;
using AbleKit.Analysis;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;

namespace Crateside.Api;

public interface ITrackWarpRequests
{
    Task<WarpApiOutcome> ApplyAsync(TrackRow row, WarpRequest request, CancellationToken ct);

    /// <summary>Saves the draft <paramref name="draftOf"/> makes from the track's lender, as the warp view's Save does; null from it writes nothing.</summary>
    Task<WarpApiOutcome> ApplyDraftAsync(
        TrackRow row,
        Func<StemWarp, WarpDraft?> draftOf,
        CancellationToken ct
    );

    WarpApiOutcome Undo(TrackRow row, WarpUndoRequest request);
}

/// <summary>
/// Applies a marker list to a track's warp through <see cref="WarpEditor"/>, the warp view's Save, and
/// puts a save back through its Undo. The saves are kept in memory for the app's lifetime.
/// </summary>
public sealed class TrackWarpRequests(
    RowWarpPlans plans,
    WarpEditor editor,
    Action<WarpSavePlan.Ready>? planned = null
) : ITrackWarpRequests
{
    private readonly ConcurrentDictionary<string, (string TrackKey, WarpSaved Save)> _saves = new(
        StringComparer.Ordinal
    );

    public Task<WarpApiOutcome> ApplyAsync(
        TrackRow row,
        WarpRequest request,
        CancellationToken ct
    ) =>
        Markers(request) is not { } markers
            ? Task.FromResult<WarpApiOutcome>(
                new WarpApiOutcome.Refused(
                    StatusCodes.Status400BadRequest,
                    "BadMarkers",
                    "markers must be at least two [seconds, beat] pairs, finite, with seconds and beats both strictly increasing."
                )
            )
            : ApplyDraftAsync(row, _ => new WarpDraft { Markers = markers }, ct);

    public async Task<WarpApiOutcome> ApplyDraftAsync(
        TrackRow row,
        Func<StemWarp, WarpDraft?> draftOf,
        CancellationToken ct
    )
    {
        var (group, _) = plans.GroupOf(row);

        if (group.Lender is not { } lender)
            return new WarpApiOutcome.Refused(
                StatusCodes.Status422UnprocessableEntity,
                "NoWarp",
                "No stem of the track holds a warp to replace."
            );

        if (draftOf(lender) is not { } draft)
            return new WarpApiOutcome.Refused(
                StatusCodes.Status422UnprocessableEntity,
                "NothingToDo",
                "The edit changes nothing on this track."
            );

        var (plan, siblings) = plans.PlanFor(row, lender);

        switch (plan)
        {
            case WarpSavePlan.Ready ready:
                planned?.Invoke(ready);

                break;
            case WarpSavePlan.NoWarp:
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status422UnprocessableEntity,
                    "NoWarp",
                    "No stem of the track holds a warp to replace."
                );
            case WarpSavePlan.Disagree(var stems):
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status409Conflict,
                    "Disagree",
                    "The stems that should share the warp hold different ones; nothing was written.",
                    Stems: stems
                );
            case WarpSavePlan.Failed(var error):
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status500InternalServerError,
                    "Failed",
                    error
                );
            default:
                throw new InvalidOperationException();
        }

        var outcome = await editor.SaveAsync((WarpSavePlan.Ready)plan, siblings, draft, ct: ct);

        switch (outcome)
        {
            case WarpSaveOutcome.Saved(var save):
                var id = Guid.NewGuid().ToString("n");
                _saves[id] = (row.TrackKey, save);

                return new WarpApiOutcome.Saved(
                    new WarpSavedResult
                    {
                        Save = id,
                        Stems = [.. save.Stems.Select(stem => stem.Path)],
                        Lent = [.. save.Lent.Select(stem => stem.Path)],
                        Shifted = [.. save.Shifted.Select(stem => stem.Path)],
                    }
                );
            case WarpSaveOutcome.Changed(var stem):
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status412PreconditionFailed,
                    "Changed",
                    "A sidecar was saved over since the save was planned; nothing was written.",
                    Stem: stem
                );
            case WarpSaveOutcome.Failed(var error):
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status500InternalServerError,
                    "Failed",
                    error
                );
            default:
                throw new InvalidOperationException();
        }
    }

    public WarpApiOutcome Undo(TrackRow row, WarpUndoRequest request)
    {
        if (
            request?.Save is not { } id
            || !_saves.TryGetValue(id, out var kept)
            || kept.TrackKey != row.TrackKey
        )
            return new WarpApiOutcome.Refused(
                StatusCodes.Status404NotFound,
                "UnknownSave",
                "This track has no such save; saves are remembered until the app restarts."
            );

        switch (editor.Undo(kept.Save))
        {
            case WarpUndoOutcome.Undone:
                _saves.TryRemove(id, out _);

                return new WarpApiOutcome.Undone();
            case WarpUndoOutcome.Changed(var stem):
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status412PreconditionFailed,
                    "Changed",
                    "A sidecar was saved over since the save; nothing was changed.",
                    Stem: stem
                );
            case WarpUndoOutcome.Failed(var error):
                return new WarpApiOutcome.Refused(
                    StatusCodes.Status500InternalServerError,
                    "Failed",
                    error
                );
            default:
                throw new InvalidOperationException();
        }
    }

    private static List<WarpMarker>? Markers(WarpRequest? request)
    {
        if (
            request?.Markers is not { Length: > 1 } pairs
            || pairs.Any(pair => pair is not { Length: 2 })
        )
            return null;

        List<WarpMarker> markers = [.. pairs.Select(pair => new WarpMarker(pair[0], pair[1]))];

        for (var i = 0; i < markers.Count; i++)
        {
            if (
                !double.IsFinite(markers[i].Seconds)
                || !double.IsFinite(markers[i].Beat)
                || (
                    i > 0
                    && (
                        markers[i].Seconds <= markers[i - 1].Seconds
                        || markers[i].Beat <= markers[i - 1].Beat
                    )
                )
            )
                return null;
        }

        return markers;
    }
}

public abstract record WarpApiOutcome
{
    private WarpApiOutcome() { }

    public sealed record Saved(WarpSavedResult Result) : WarpApiOutcome;

    public sealed record Undone : WarpApiOutcome;

    public sealed record Refused(
        int Status,
        string Outcome,
        string Why,
        IReadOnlyList<string>? Stems = null,
        string? Stem = null
    ) : WarpApiOutcome;
}

public sealed record WarpRequest
{
    /// <summary>The markers Live shows, each <c>[seconds, beat]</c>; at least two, both columns strictly increasing.</summary>
    public double[][]? Markers { get; init; }
}

public sealed record WarpUndoRequest
{
    /// <summary>The <c>save</c> a warp action returned.</summary>
    public string? Save { get; init; }
}

/// <summary>What a warp action wrote.</summary>
public sealed record WarpSavedResult
{
    /// <summary>Names this save for undo, until the app restarts.</summary>
    public required string Save { get; init; }

    /// <summary>The stems whose sidecars took the markers.</summary>
    public required IReadOnlyList<string> Stems { get; init; }

    /// <summary>The copies crateside lent the warp to, written again from the stems.</summary>
    public required IReadOnlyList<string> Lent { get; init; }

    /// <summary>The added sources whose warps were derived from the new one.</summary>
    public required IReadOnlyList<string> Shifted { get; init; }
}

/// <summary>Why a warp action wrote nothing (or, for <c>Failed</c>, put back what it had written).</summary>
public sealed record WarpRefusal
{
    public required int Status { get; init; }

    /// <summary>BadMarkers, NoWarp, Disagree, Changed, Failed or UnknownSave.</summary>
    public required string Outcome { get; init; }

    public required string Title { get; init; }

    /// <summary>For Disagree: the stems holding different warps.</summary>
    public IReadOnlyList<string>? Stems { get; init; }

    /// <summary>For Changed: the sidecar that was saved over.</summary>
    public string? Stem { get; init; }
}

public sealed record WarpUndone
{
    public bool Undone { get; init; } = true;
}
