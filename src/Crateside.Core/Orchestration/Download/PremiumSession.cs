using System.Text.Json;
using System.Text.Json.Serialization;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Download;

/// <summary>Whether downloads are asked for Premium audio or take the best on offer (ADR 0128).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PremiumAudio>))]
public enum PremiumAudio
{
    Premium,
    NonPremium,
}

/// <summary>What the session check said, by the names <c>stemforge-cli session</c> writes.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SessionOutcome>))]
public enum SessionOutcome
{
    Premium,
    AccountNotPremium,
    NotSignedIn,
    CookiesUnreadable,
    NoCookieSource,

    /// <summary>YouTube's page no longer says whether the session is signed in.</summary>
    Undetermined,

    /// <summary>The check could not reach its test tracks.</summary>
    Unknown,
}

/// <summary>YouTube downloads are stopped: why, since when, and when the session was last checked.</summary>
public sealed record DownloadPause
{
    public required SessionOutcome Reason { get; init; }

    public required DateTimeOffset Since { get; init; }

    public required DateTimeOffset CheckedAt { get; init; }

    /// <summary>When a later check got no answer, which leaves <see cref="Reason"/> as it was.</summary>
    public DateTimeOffset? UnansweredAt { get; init; }
}

/// <summary>A pause's reason in the few words a row or a refusal gives it.</summary>
public static class SessionWords
{
    /// <summary>What a track says of itself while the pause holds it up.</summary>
    public const string Waiting = "waiting on YouTube";

    public static string Short(SessionOutcome reason) =>
        reason switch
        {
            SessionOutcome.AccountNotPremium => "the signed-in account has no Premium",
            SessionOutcome.NotSignedIn => "not signed in to YouTube",
            SessionOutcome.CookiesUnreadable => "the browser's cookies cannot be read",
            SessionOutcome.NoCookieSource => "no cookie source is set in StemForge",
            SessionOutcome.Undetermined => "it cannot be told whether the browser is signed in",
            _ => "the session could not be checked",
        };
}

/// <summary>The Premium setting and the pause, kept in <c>%APPDATA%\crateside\premium.json</c>.</summary>
public sealed record PremiumSettings
{
    public PremiumAudio Audio { get; init; }

    public DownloadPause? Pause { get; init; }
}

/// <summary>
/// Whether a YouTube download must be Premium, and the pause a bad session puts on downloads
/// (ADR 0128).
/// </summary>
public sealed class PremiumSession(
    CratesidePaths paths,
    IProcessRunner processes,
    TrackInstructionStore? instructions = null,
    StageSignals? signals = null,
    StageHub? hub = null,
    TimeProvider? time = null,
    string stemforge = "stemforge-cli"
)
{
    public static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(15);

    private readonly string _path = paths.PremiumFile;
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private PremiumSettings? _settings;

    /// <summary>Never throws: an unreadable file reads as Premium and not paused.</summary>
    public PremiumSettings Read()
    {
        lock (_gate)
            return _settings ??=
                PremiumJsonContext.Default.PremiumSettings.ReadFileOrDefault(_path) ?? new();
    }

    public PremiumAudio Audio => Read().Audio;

    /// <summary>The pause in force, or null.</summary>
    public DownloadPause? Pause =>
        Read() is { Audio: PremiumAudio.Premium, Pause: var pause } ? pause : null;

    /// <summary>Whether fetching this has to ask for Premium: a YouTube upload the user has not accepted as it is.</summary>
    public bool Requires(string url) =>
        Audio is PremiumAudio.Premium
        && YouTubeUrl.TryGetVideoId(url, out var id)
        && instructions
            ?.Read()
            .Any(track => id.Equals(track.AcceptedUpload, StringComparison.Ordinal))
            is not true;

    /// <summary>Whether the pause stops this download, which it does to every YouTube one.</summary>
    public bool Holds(string url) => Pause is not null && YouTubeUrl.TryGetVideoId(url, out _);

    /// <summary>Whether only the download stage may fetch this, so nothing else passes the URL on.</summary>
    public bool MustFetchFirst(string url) => Requires(url) || Holds(url);

    /// <summary>Whether this download's shortfall still holds its track up.</summary>
    public bool Stops(Acquisition? acquisition) =>
        acquisition?.Stops is true && Audio is PremiumAudio.Premium;

    /// <summary>
    /// Whether separation must leave this track to the download stage: nothing is held for it, and
    /// fetching it is not separation's to do.
    /// </summary>
    public Func<WorkItem, bool> AwaitsDownload(WorkingSet workingSet, JobStore jobs) =>
        item =>
            SeparationRecipe.For(item.Plan, item.Inventory).CutsOwnSource
            // The file lands before it is tagged, so an open download is not a held source yet.
            && (
                !workingSet.TryGetSource(item.TrackKey, out _)
                || jobs.TryGet(item.TrackKey, JobStage.Download, out var download)
                    && download.IsOpen
            )
            && MustFetchFirst(
                item.StatedSourceUrl is { Length: > 0 } stated ? stated : item.WatchUrl
            );

    /// <summary>Choosing Non-premium ends a pause.</summary>
    public void Choose(PremiumAudio audio) =>
        Change(settings =>
            settings with
            {
                Audio = audio,
                Pause = audio is PremiumAudio.Premium ? settings.Pause : null,
            }
        );

    /// <summary>Pauses YouTube downloads, or restates why they are paused.</summary>
    public void Refused(SessionOutcome reason)
    {
        var now = _time.GetUtcNow();

        Change(settings =>
            settings.Audio is PremiumAudio.NonPremium
                ? settings
                : settings with
                {
                    Pause = new DownloadPause
                    {
                        Reason = reason,
                        Since = settings.Pause?.Since ?? now,
                        CheckedAt = now,
                    },
                }
        );
    }

    /// <summary>Checks the session while paused, and ends the pause on <c>Premium</c>; returns the pause left.</summary>
    public async Task<DownloadPause?> CheckAsync(CancellationToken ct = default)
    {
        if (Pause is null)
            return null;

        var outcome = await AskAsync(ct);
        var now = _time.GetUtcNow();

        Change(settings =>
            settings.Pause is not { } pause
                ? settings
                : settings with
                {
                    Pause = outcome switch
                    {
                        SessionOutcome.Premium => null,
                        SessionOutcome.Unknown => pause with { UnansweredAt = now },
                        _ => pause with { Reason = outcome, CheckedAt = now, UnansweredAt = null },
                    },
                }
        );

        return Pause;
    }

    /// <summary><see cref="CheckAsync"/> once <see cref="CheckEvery"/> has passed since the last one.</summary>
    public async Task<DownloadPause?> CheckIfDueAsync(CancellationToken ct = default) =>
        Pause is { } pause
        && _time.GetUtcNow() - (pause.UnansweredAt ?? pause.CheckedAt) >= CheckEvery
            ? await CheckAsync(ct)
            : Pause;

    private async Task<SessionOutcome> AskAsync(CancellationToken ct)
    {
        ProcessOutcome outcome;

        try
        {
            outcome = await processes.RunAsync(
                new ProcessRequest(stemforge, ["session", "--json"])
                {
                    Timeout = ProcessRequest.QueryTimeout,
                },
                ct
            );
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return SessionOutcome.Unknown;
        }

        // Exit code 1 is any outcome but Premium, so the JSON is read either way.
        var start = outcome.StandardOutput.IndexOf('{');

        if (start < 0)
            return SessionOutcome.Unknown;

        try
        {
            var said = JsonSerializer.Deserialize(
                outcome.StandardOutput[start..],
                StemForgeJsonContext.Default.SessionReport
            );

            return
                Enum.TryParse<SessionOutcome>(said?.Outcome, out var named) && Enum.IsDefined(named)
                ? named
                : SessionOutcome.Unknown;
        }
        catch (JsonException)
        {
            return SessionOutcome.Unknown;
        }
    }

    private void Change(Func<PremiumSettings, PremiumSettings> change)
    {
        bool released;

        lock (_gate)
        {
            var before = Read();
            var after = change(before);

            if (after == before)
                return;

            _settings = after;
            released =
                before.Pause is not null && after.Pause is null
                || before.Audio != after.Audio && after.Audio is PremiumAudio.NonPremium;

            try
            {
                PremiumJsonContext.Default.PremiumSettings.WriteFile(_path, after);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        if (released)
            signals?.Wake(JobStage.Download, JobStage.Verdict);

        hub?.Publish(new StageChange { Stage = JobStage.Download });
    }
}

/// <summary><c>stemforge-cli session --json</c>.</summary>
internal sealed record SessionReport
{
    public string? Outcome { get; init; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(PremiumSettings))]
internal sealed partial class PremiumJsonContext : JsonSerializerContext { }
