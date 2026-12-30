using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crateside.Core.Ledger;
using Crateside.Core.Marks;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Pairing;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Scalar.AspNetCore;

namespace Crateside.Api;

/// <summary>The JSON API under <c>/api</c>: what the pages read, serialized as they read it (#167), and named actions (#172).</summary>
public static class CratesideApi
{
    /// <summary>How old the rows may be before a request rebuilds them first, as the pages allow.</summary>
    private static readonly TimeSpan Freshness = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddCratesideApi(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default);
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.SerializerOptions.IncludeFields = true;
        });
        // Binding failures throw in every environment, so ApiBindingErrors answers them with a body.
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        services.AddOpenApi(options =>
            options.AddDocumentTransformer(
                (document, _, _) =>
                {
                    document.Info.Title = "crateside";
                    document.Info.Description =
                        "JSON over what crateside's pages show and a few named actions, on localhost only. See docs/api.md.";

                    return Task.CompletedTask;
                }
            )
        );

        return services;
    }

    /// <summary>The endpoints, the OpenAPI document at <c>/openapi/v1.json</c>, and Scalar at <c>/scalar</c>.</summary>
    public static IEndpointRouteBuilder MapCratesideApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapOpenApi();
        endpoints.MapScalarApiReference(options => options.WithTitle("crateside API"));

        var tracks = endpoints.MapGroup("/api/tracks").WithTags("Tracks");

        tracks
            .MapGet(string.Empty, ListAsync)
            .WithName("ListTracks")
            .WithSummary("The Tracks page's rows, narrowed as its filters narrow them.");
        tracks
            .MapGet("/{trackKey}", ReadAsync)
            .WithName("GetTrack")
            .WithSummary(
                "One track: its row, verdict evidence, job history, stems with their warps, and its store records."
            );

        tracks
            .MapPost("/{trackKey}/rejudge", RejudgeAsync)
            .WithName("RejudgeTrack")
            .WithSummary(
                "Queue a re-judge of a track, or judge chosen stretches of it now, recorded under who asked."
            );

        tracks
            .MapPost("/{trackKey}/key", RecordKeyAsync)
            .WithName("RecordTrackKey")
            .WithSummary(
                "Record a call of the user's on a track's key, sure or not, as the song page's key picker does; recorded under who asked."
            );
        tracks
            .MapPut("/{trackKey}/key/sureness", SetSurenessAsync)
            .WithName("SetTrackKeySureness")
            .WithSummary(
                "Record the key that stands again as sure or not sure; recorded under who asked."
            );

        tracks
            .MapPost("/{trackKey}/rename", RenameAsync)
            .WithName("RenameTrack")
            .WithSummary(
                "Rename a song as the song page's rename button does, recorded under who asked; dryRun=true returns the plan and changes nothing."
            );

        tracks
            .MapPost("/{trackKey}/warp", ApplyWarpAsync)
            .WithName("ApplyTrackWarp")
            .WithSummary(
                "Save a marker list over the track's warp as the warp view's Save does: the same stems, copies, backups and records. Returns a save id for undo."
            )
            .Produces<WarpSavedResult>()
            .Produces<WarpRefusal>(StatusCodes.Status400BadRequest)
            .Produces<WarpRefusal>(StatusCodes.Status409Conflict)
            .Produces<WarpRefusal>(StatusCodes.Status412PreconditionFailed)
            .Produces<WarpRefusal>(StatusCodes.Status422UnprocessableEntity);
        tracks
            .MapPost("/{trackKey}/warp/undo", UndoWarpAsync)
            .WithName("UndoTrackWarp")
            .WithSummary(
                "Put back every sidecar a warp save wrote, as the warp view's Undo does; the save is remembered until the app restarts."
            )
            .Produces<WarpUndone>()
            .Produces<WarpRefusal>(StatusCodes.Status404NotFound)
            .Produces<WarpRefusal>(StatusCodes.Status412PreconditionFailed);

        tracks
            .MapPost("/clip-starts/true-up", TrueUpClipStartsAsync)
            .WithName("TrueUpClipStarts")
            .WithSummary(
                "Put every library track's default clip start that sits off a bar line of Live's ruler onto the nearest bar line, shifting each track's beats and leaving its audio where it is; tracks in Staging are skipped. dryRun defaults to true and lists what would change; pass dryRun=false to write."
            )
            .Produces<ClipStartTrueUpReport>();

        tracks.MapMerge();

        endpoints
            .MapPost("/api/drum-cuts/warp", WarpDrumCuts)
            .WithTags("Tracks")
            .WithName("WarpDrumCuts")
            .WithSummary(
                "Give every DrumSep cut Live has analyzed its song's warp, the ones analyzed before crateside watched them included; a saved warp of the cut's own is kept. dryRun defaults to true and lists what would change; pass dryRun=false to write."
            )
            .Produces<DrumCutReport>();

        tracks
            .MapPut("/{trackKey}/marks/{mark}", SetMarkAsync)
            .WithName("SetTrackMark")
            .WithSummary("Mark a track (ChangesKey or OddBars), recorded under who asked.");
        tracks
            .MapDelete("/{trackKey}/marks/{mark}", ClearMarkAsync)
            .WithName("ClearTrackMark")
            .WithSummary("Clear a track's mark, recorded under who asked.");

        tracks
            .MapPost("/{trackKey}/pages/seen", PageSeenAsync)
            .WithName("MarkTrackPageSeen")
            .WithSummary(
                "Keep that a page the verdict cites has been seen as it stands now, so only a later change is flagged; recorded under who asked."
            );
        tracks
            .MapPut("/{trackKey}/pages/related", RelatePageAsync)
            .WithName("ConfirmRelatedRecording")
            .WithSummary(
                "Confirm that a page is about a related recording, so it counts with its keys moved by the shift; recorded under who asked."
            );
        tracks
            .MapPut("/{trackKey}/pages/own", OwnPageAsync)
            .WithName("ConfirmOwnRecording")
            .WithSummary(
                "Say that a page proposed as a related recording is about the track's own, so it counts as any page does; taken back with DELETE pages/related; recorded under who asked."
            );
        tracks
            .MapDelete("/{trackKey}/pages/related", UnrelatePageAsync)
            .WithName("ClearRelatedRecording")
            .WithSummary(
                "Take back a confirmed related recording, or that a page is the track's own; recorded under who asked."
            );

        tracks
            .MapPost("/{trackKey}/measuring-exclusions", MarkNotFitAsync)
            .WithName("MarkTrackNotFitForMeasuring")
            .WithSummary(
                "Mark the whole track, or one stretch of it, as not fit for measuring detectors, with the reason, recorded under who asked."
            );
        tracks
            .MapDelete("/{trackKey}/measuring-exclusions", LiftNotFitAsync)
            .WithName("LiftTrackNotFitForMeasuring")
            .WithSummary(
                "Lift one marked stretch (give its range, or startSeconds and endSeconds), or the whole mark when none is given, recorded under who asked."
            );

        var premium = endpoints.MapGroup("/api/premium").WithTags("Premium");

        premium
            .MapGet(string.Empty, ReadPremiumAsync)
            .WithName("GetPremium")
            .WithSummary(
                "The Premium setting, whether YouTube downloads are paused and why, and how many wait."
            );
        premium
            .MapPut(string.Empty, ChoosePremiumAsync)
            .WithName("SetPremium")
            .WithSummary("Choose Premium or NonPremium audio; NonPremium ends a pause.");
        premium
            .MapPost("/check", CheckPremiumAsync)
            .WithName("CheckPremiumSession")
            .WithSummary(
                "Check the YouTube session now; Premium ends a pause. Does nothing while not paused."
            );

        premium
            .MapGet("/upgrade", ReadUpgrade)
            .WithName("GetPremiumUpgrade")
            .WithSummary(
                "The tracks below Premium with the GPU estimate, and how far the upgrade asked for has come."
            );
        premium
            .MapPost("/upgrade", StartUpgrade)
            .WithName("StartPremiumUpgrade")
            .WithSummary(
                "Bring every track below Premium up to it, replacing its files where they are; only on the user's word."
            );
        premium
            .MapPost("/upgrade/stop", StopUpgrade)
            .WithName("StopPremiumUpgrade")
            .WithSummary("Drop every track whose files have not started to be replaced.");
        tracks
            .MapPost("/{trackKey}/premium", StartTrackUpgrade)
            .WithName("StartTrackPremiumUpgrade")
            .WithSummary(
                "Bring one track below Premium up to it, replacing its files where they are; only on the user's word."
            );

        endpoints
            .MapGet("/api/stages", ReadStagesAsync)
            .WithTags("Stages")
            .WithName("ListStages")
            .WithSummary(
                "Each worker's state and, for every track waiting on it, whether the selector picks it and why not."
            );

        endpoints
            .MapGet("/api/measuring-exclusions", ReadExclusionsAsync)
            .WithTags("Tracks")
            .WithName("ListMeasuringExclusions")
            .WithSummary(
                "The tracks, and stretches of tracks, marked as not fit for measuring detectors, by video ID."
            );

        return endpoints;
    }

    private static async Task<
        Results<Accepted<RejudgeAccepted>, NotFound<ProblemDetails>, ProblemHttpResult>
    > RejudgeAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        RejudgeRequest request,
        TracksService tracks,
        IRejudgeRequests rejudges,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        if (
            tracks.Current?.Rows.FirstOrDefault(row =>
                row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
            )
            is not { } found
        )
            return TypedResults.NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = $"crateside has no track for {trackKey}",
                }
            );

        return rejudges.Request(found, request) switch
        {
            RejudgeOutcome.Accepted(var result) => TypedResults.Accepted(
                $"/api/tracks/{trackKey}",
                result
            ),
            RejudgeOutcome.Refused(var status, var why) => TypedResults.Problem(
                why,
                statusCode: status,
                title: "The re-judge was not queued"
            ),
            _ => throw new UnreachableException(),
        };
    }

    private static async Task<
        Results<Ok<KeyCallView>, NotFound<ProblemDetails>, ProblemHttpResult>
    > RecordKeyAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        KeyCallRequest request,
        TracksService tracks,
        KeyCalls calls,
        CancellationToken ct
    )
    {
        if (request.RequestedBy?.Trim() is not { Length: > 0 } by)
            return Refused(StatusCodes.Status400BadRequest, Unnamed);

        if (MusicKey.FromString(request.Key ?? string.Empty) is not { } key)
            return Refused(
                StatusCodes.Status400BadRequest,
                "key is required, such as \"G minor\" or \"Bb major\""
            );

        DiatonicMode? mode = null;

        if (request.Mode is { Length: > 0 } named)
        {
            if (
                !Enum.TryParse<DiatonicMode>(named, ignoreCase: true, out var parsed)
                || parsed is DiatonicMode.Ionian or DiatonicMode.Aeolian
                || !Enum.IsDefined(parsed)
            )
                return Refused(
                    StatusCodes.Status400BadRequest,
                    "mode is Dorian, Phrygian, Lydian, Mixolydian or Locrian, or left out"
                );

            mode = parsed;
        }

        if (await RowAsync(tracks, trackKey, ct) is not { } row)
            return NoTrack(trackKey);

        if (!row.HasUpload)
            return Refused(StatusCodes.Status409Conflict, "this track has no upload");

        return Answer(
            trackKey,
            by,
            await calls.RecordAsync(row, key, mode, request.Sure ?? true, by, ct)
        );
    }

    private static async Task<
        Results<Ok<KeyCallView>, NotFound<ProblemDetails>, ProblemHttpResult>
    > SetSurenessAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        SurenessRequest request,
        TracksService tracks,
        KeyCalls calls,
        CancellationToken ct
    )
    {
        if (request.RequestedBy?.Trim() is not { Length: > 0 } by)
            return Refused(StatusCodes.Status400BadRequest, Unnamed);

        if (request.Sure is not { } sure)
            return Refused(StatusCodes.Status400BadRequest, "sure is required: true or false");

        if (await RowAsync(tracks, trackKey, ct) is not { } row)
            return NoTrack(trackKey);

        return Answer(trackKey, by, await calls.SetSurenessAsync(row, sure, by, ct));
    }

    private const string Unnamed =
        "requestedBy is required: name who is asking, such as \"agent: coordination\"";

    private static async Task<TrackRow?> RowAsync(
        TracksService tracks,
        string trackKey,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        return tracks.Current?.Rows.FirstOrDefault(row =>
            row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
        );
    }

    private static NotFound<ProblemDetails> NoTrack(string trackKey) =>
        TypedResults.NotFound(
            new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = $"crateside has no track for {trackKey}",
            }
        );

    private static ProblemHttpResult Refused(int status, string why) =>
        TypedResults.Problem(why, statusCode: status, title: "The call was not recorded");

    private static Results<Ok<KeyCallView>, NotFound<ProblemDetails>, ProblemHttpResult> Answer(
        string trackKey,
        string by,
        KeyCallOutcome outcome
    ) =>
        outcome switch
        {
            KeyCallOutcome.Recorded(var result) => TypedResults.Ok(
                new KeyCallView
                {
                    VideoId = trackKey,
                    Key = result.Key,
                    Sure = result.Sure,
                    ConfidenceBefore = result.Before,
                    Confidence = result.After,
                    RequestedBy = by,
                }
            ),
            KeyCallOutcome.Refused(var why) => Refused(StatusCodes.Status409Conflict, why),
            _ => throw new UnreachableException(),
        };

    private static async Task<
        Results<Ok<RenameResult>, NotFound<ProblemDetails>, ProblemHttpResult>
    > RenameAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        RenameRequest request,
        ITrackRenameRequests renames,
        TracksService tracks,
        [Description("Return the plan (files, sets, any refusal) and change nothing.")]
            bool dryRun = false,
        CancellationToken ct = default
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        if (
            tracks.Current?.Rows.FirstOrDefault(row =>
                row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
            )
            is not { } found
        )
            return TypedResults.NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = $"crateside has no track for {trackKey}",
                }
            );

        switch (renames.Request(found, request, dryRun))
        {
            case RenameApiOutcome.Done(var result):
                if (!dryRun)
                    await tracks.RefreshAsync(ct);

                return TypedResults.Ok(result);
            case RenameApiOutcome.Refused(var status, var why):
                return TypedResults.Problem(
                    why,
                    statusCode: status,
                    title: "The rename did not happen"
                );
            default:
                throw new UnreachableException();
        }
    }

    private static Ok<DrumCutReport> WarpDrumCuts(
        DrumCutWarps cuts,
        [Description("List what would change and write nothing; true unless given as false.")]
            bool dryRun = true
    ) => TypedResults.Ok(new DrumCutReport(dryRun, cuts.WarpAll(dryRun)));

    private static async Task<Ok<ClipStartTrueUpReport>> TrueUpClipStartsAsync(
        IClipStartTrueUps trueUps,
        TracksService tracks,
        [Description("List what would change and write nothing; true unless given as false.")]
            bool dryRun = true,
        CancellationToken ct = default
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        var report = await trueUps.RunAsync(tracks.Current?.Rows ?? [], dryRun, ct);

        if (!dryRun)
            await tracks.RefreshAsync(ct);

        return TypedResults.Ok(report);
    }

    private static async Task<IResult> ApplyWarpAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] WarpRequest request,
        ITrackWarpRequests warps,
        TracksService tracks,
        CancellationToken ct
    )
    {
        if (await FindAsync(trackKey, tracks, ct) is not { } found)
            return UnknownTrack(trackKey);

        var outcome = await warps.ApplyAsync(found, request, ct);

        if (outcome is WarpApiOutcome.Saved)
            await tracks.RefreshAsync(ct);

        return WarpResult(outcome);
    }

    private static async Task<IResult> UndoWarpAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] WarpUndoRequest request,
        ITrackWarpRequests warps,
        TracksService tracks,
        CancellationToken ct
    )
    {
        if (await FindAsync(trackKey, tracks, ct) is not { } found)
            return UnknownTrack(trackKey);

        var outcome = warps.Undo(found, request);

        if (outcome is WarpApiOutcome.Undone)
            await tracks.RefreshAsync(ct);

        return WarpResult(outcome);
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

    private static IResult UnknownTrack(string trackKey) =>
        TypedResults.Json(
            new WarpRefusal
            {
                Status = StatusCodes.Status404NotFound,
                Outcome = "UnknownTrack",
                Title = $"crateside has no track for {trackKey}",
            },
            statusCode: StatusCodes.Status404NotFound
        );

    private static IResult WarpResult(WarpApiOutcome outcome) =>
        outcome switch
        {
            WarpApiOutcome.Saved(var result) => TypedResults.Ok(result),
            WarpApiOutcome.Undone => TypedResults.Ok(new WarpUndone()),
            WarpApiOutcome.Refused refused => TypedResults.Json(
                new WarpRefusal
                {
                    Status = refused.Status,
                    Outcome = refused.Outcome,
                    Title = refused.Why,
                    Stems = refused.Stems,
                    Stem = refused.Stem,
                },
                statusCode: refused.Status
            ),
            _ => throw new UnreachableException(),
        };

    private static Task<
        Results<Ok<MarkChanged>, NotFound<ProblemDetails>, ProblemHttpResult>
    > SetMarkAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [Description("ChangesKey or OddBars.")] string mark,
        [FromBody] MarkRequest request,
        TracksService tracks,
        ITrackMarkRequests marks,
        CancellationToken ct
    ) => ChangeMarkAsync(trackKey, mark, marked: true, request, tracks, marks, ct);

    private static Task<
        Results<Ok<MarkChanged>, NotFound<ProblemDetails>, ProblemHttpResult>
    > ClearMarkAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [Description("ChangesKey or OddBars.")] string mark,
        [FromBody] MarkRequest request,
        TracksService tracks,
        ITrackMarkRequests marks,
        CancellationToken ct
    ) => ChangeMarkAsync(trackKey, mark, marked: false, request, tracks, marks, ct);

    private static Task<
        Results<Ok<PageRecorded>, NotFound<ProblemDetails>, ProblemHttpResult>
    > PageSeenAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] PageSeenRequest request,
        TracksService tracks,
        IPageRequests pages,
        CancellationToken ct
    ) => ChangePageAsync(trackKey, tracks, row => Task.FromResult(pages.Seen(row, request)), ct);

    private static Task<
        Results<Ok<PageRecorded>, NotFound<ProblemDetails>, ProblemHttpResult>
    > RelatePageAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] RelatedPageRequest request,
        TracksService tracks,
        IPageRequests pages,
        CancellationToken ct
    ) => ChangePageAsync(trackKey, tracks, row => pages.RelateAsync(row, request, ct), ct);

    private static Task<
        Results<Ok<PageRecorded>, NotFound<ProblemDetails>, ProblemHttpResult>
    > OwnPageAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] PageSeenRequest request,
        TracksService tracks,
        IPageRequests pages,
        CancellationToken ct
    ) => ChangePageAsync(trackKey, tracks, row => pages.OwnRecordingAsync(row, request, ct), ct);

    private static Task<
        Results<Ok<PageRecorded>, NotFound<ProblemDetails>, ProblemHttpResult>
    > UnrelatePageAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] PageSeenRequest request,
        TracksService tracks,
        IPageRequests pages,
        CancellationToken ct
    ) => ChangePageAsync(trackKey, tracks, row => pages.UnrelateAsync(row, request, ct), ct);

    private static async Task<
        Results<Ok<PageRecorded>, NotFound<ProblemDetails>, ProblemHttpResult>
    > ChangePageAsync(
        string trackKey,
        TracksService tracks,
        Func<TrackRow, Task<PageRequestOutcome>> change,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        if (
            tracks.Current?.Rows.FirstOrDefault(row =>
                row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
            )
            is not { } found
        )
            return TypedResults.NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = $"crateside has no track for {trackKey}",
                }
            );

        switch (await change(found))
        {
            case PageRequestOutcome.Recorded(var result):
                await tracks.RefreshAsync(ct);

                return TypedResults.Ok(result);
            case PageRequestOutcome.Refused(var status, var why):
                return TypedResults.Problem(
                    why,
                    statusCode: status,
                    title: "The page was not changed"
                );
            default:
                throw new UnreachableException();
        }
    }

    private static async Task<
        Results<Ok<MarkChanged>, NotFound<ProblemDetails>, ProblemHttpResult>
    > ChangeMarkAsync(
        string trackKey,
        string mark,
        bool marked,
        MarkRequest request,
        TracksService tracks,
        ITrackMarkRequests marks,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        if (
            tracks.Current?.Rows.FirstOrDefault(row =>
                row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
            )
            is not { } found
        )
            return TypedResults.NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = $"crateside has no track for {trackKey}",
                }
            );

        switch (marks.Change(found, mark, marked, request))
        {
            case MarkOutcome.Changed(var result):
                await tracks.RefreshAsync(ct);

                return TypedResults.Ok(result);
            case MarkOutcome.Refused(var status, var why):
                return TypedResults.Problem(
                    why,
                    statusCode: status,
                    title: "The mark was not changed"
                );
            default:
                throw new UnreachableException();
        }
    }

    private static Task<
        Results<Ok<TrackExclusion>, NotFound<ProblemDetails>, ProblemHttpResult>
    > MarkNotFitAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] MeasuringExclusionRequest request,
        TracksService tracks,
        IMeasuringExclusionRequests exclusions,
        CancellationToken ct
    ) => ChangeExclusionAsync(trackKey, remove: false, request, tracks, exclusions, ct);

    private static Task<
        Results<Ok<TrackExclusion>, NotFound<ProblemDetails>, ProblemHttpResult>
    > LiftNotFitAsync(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        [FromBody] MeasuringExclusionRequest request,
        TracksService tracks,
        IMeasuringExclusionRequests exclusions,
        CancellationToken ct
    ) => ChangeExclusionAsync(trackKey, remove: true, request, tracks, exclusions, ct);

    private static async Task<
        Results<Ok<TrackExclusion>, NotFound<ProblemDetails>, ProblemHttpResult>
    > ChangeExclusionAsync(
        string trackKey,
        bool remove,
        MeasuringExclusionRequest request,
        TracksService tracks,
        IMeasuringExclusionRequests exclusions,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        if (
            tracks.Current?.Rows.FirstOrDefault(row =>
                row.TrackKey.Equals(trackKey, StringComparison.Ordinal)
            )
            is not { } found
        )
            return TypedResults.NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = $"crateside has no track for {trackKey}",
                }
            );

        switch (remove ? exclusions.Remove(found, request) : exclusions.Add(found, request))
        {
            case MeasuringOutcome.Changed(var result):
                await tracks.RefreshAsync(ct);

                return TypedResults.Ok(result);
            case MeasuringOutcome.Refused(var status, var why):
                return TypedResults.Problem(
                    why,
                    statusCode: status,
                    title: status is StatusCodes.Status404NotFound
                        ? "No such stretch"
                        : "Not changed"
                );
            default:
                throw new UnreachableException();
        }
    }

    private static async Task<Ok<PremiumView>> ReadPremiumAsync(
        IPremiumViewReader premium,
        CancellationToken ct
    ) => TypedResults.Ok(await premium.ReadAsync(ct));

    private static async Task<Ok<PremiumView>> ChoosePremiumAsync(
        PremiumRequest request,
        IPremiumViewReader premium,
        CancellationToken ct
    ) => TypedResults.Ok(await premium.ChooseAsync(request.Audio, ct));

    private static async Task<Ok<PremiumView>> CheckPremiumAsync(
        IPremiumViewReader premium,
        CancellationToken ct
    ) => TypedResults.Ok(await premium.CheckAsync(ct));

    private static Ok<PremiumUpgradeView> ReadUpgrade(IPremiumUpgrades upgrades) =>
        TypedResults.Ok(upgrades.Read());

    private static Ok<PremiumUpgradeView> StartUpgrade(IPremiumUpgrades upgrades) =>
        TypedResults.Ok(upgrades.Start());

    private static Ok<PremiumUpgradeView> StopUpgrade(IPremiumUpgrades upgrades) =>
        TypedResults.Ok(upgrades.Stop());

    private static Ok<PremiumUpgradeView> StartTrackUpgrade(
        [Description("The track key, as in /song/{trackKey}.")] string trackKey,
        IPremiumUpgrades upgrades
    ) => TypedResults.Ok(upgrades.Start(trackKey));

    private static async Task<Ok<StagesView>> ReadStagesAsync(
        IStagesReader stages,
        CancellationToken ct
    ) => TypedResults.Ok(await stages.ReadAsync(ct));

    private static async Task<Ok<MeasuringExclusionsView>> ReadExclusionsAsync(
        TracksService tracks,
        MeasuringExclusionsReader exclusions,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        return TypedResults.Ok(exclusions.Read());
    }

    private static async Task<Results<Ok<TracksView>, ProblemHttpResult>> ListAsync(
        TracksService tracks,
        [Description("The Tracks page's view: Unfinished when not given.")]
            TrackFilter filter = TrackFilter.Unfinished,
        [Description(
            "Matches names (any order, ignoring case, accents and punctuation) or a video ID across every track, ignoring the filter, as the page's search does; near matches when nothing matches exactly, with nearMatches true."
        )]
            string? search = null,
        [Description("Only rows tagged with this familiarity.")] string? familiarity = null,
        CancellationToken ct = default
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        return tracks.Current is { } view
            ? TypedResults.Ok(
                string.IsNullOrWhiteSpace(search)
                    ? view with
                    {
                        Rows = [.. view.Rows.Narrow(filter, familiarity: familiarity)],
                    }
                : view.Rows.Search(search) is var found
                    ? view with
                    {
                        Rows = found.Rows,
                        NearMatches = found.NearMatches,
                    }
                : view
            )
            : TypedResults.Problem(
                tracks.LastError,
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "The rows have not been read yet"
            );
    }

    /// <summary>A missing track's 404 carries a body, so the status code pages leave it alone.</summary>
    private static async Task<Results<Ok<TrackDetails>, NotFound<ProblemDetails>>> ReadAsync(
        [Description(
            "The track key, as in /song/{trackKey}: a YouTube video ID, or what ADR 0077 keys any other source by."
        )]
            string trackKey,
        TracksService tracks,
        TrackDetailsReader details,
        CancellationToken ct
    )
    {
        await tracks.EnsureFreshAsync(Freshness, ct);

        return details.Read(trackKey) is { } found
            ? TypedResults.Ok(found)
            : TypedResults.NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = $"crateside has no track for {trackKey}",
                }
            );
    }
}

[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    UseStringEnumConverter = true,
    IncludeFields = true
)]
[JsonSerializable(typeof(TracksView))]
[JsonSerializable(typeof(TrackDetails))]
[JsonSerializable(typeof(MeasuringExclusionsView))]
[JsonSerializable(typeof(StagesView))]
[JsonSerializable(typeof(PremiumView))]
[JsonSerializable(typeof(PremiumRequest))]
[JsonSerializable(typeof(KeyCallRequest))]
[JsonSerializable(typeof(SurenessRequest))]
[JsonSerializable(typeof(KeyCallView))]
[JsonSerializable(typeof(RejudgeRequest))]
[JsonSerializable(typeof(RejudgeAccepted))]
[JsonSerializable(typeof(RenameRequest))]
[JsonSerializable(typeof(RenameResult))]
[JsonSerializable(typeof(Crateside.Core.Orchestration.Edits.MergeReview))]
[JsonSerializable(typeof(MergeRequest))]
[JsonSerializable(typeof(MergeResult))]
[JsonSerializable(typeof(WarpRequest))]
[JsonSerializable(typeof(WarpUndoRequest))]
[JsonSerializable(typeof(WarpSavedResult))]
[JsonSerializable(typeof(WarpRefusal))]
[JsonSerializable(typeof(WarpUndone))]
[JsonSerializable(typeof(DrumCutReport))]
internal sealed partial class ApiJsonContext : JsonSerializerContext { }

public sealed record PremiumRequest
{
    public required PremiumAudio Audio { get; init; }
}

public sealed record DrumCutReport(bool DryRun, IReadOnlyList<DrumCutResult> Cuts);
