using System.Text.Json;
using Crateside.Core.MusicBrainz;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Core.Orchestration.Download;

/// <summary>
/// Fetches one source through <c>stemforge-cli download</c>, which writes the provenance every
/// reader joins on (ADR 0005 §4).
/// </summary>
public sealed class DownloadRunner(
    IProcessRunner processes,
    string stemforge = "stemforge-cli",
    ResolvedNameStore? names = null,
    TrackYearStore? years = null,
    PremiumSession? premium = null
)
{
    /// <summary>
    /// Names a YouTube track by YouTube Music's English title where it has one, whatever StemForge's saved
    /// setting says, so that every file crateside asks for is named the same way (StemForge 0.7.0).
    /// </summary>
    internal static readonly string[] EnglishNames = ["--metadata-language", "en"];

    /// <summary>
    /// The language arguments for a track: a track already named by StemForge's own setting keeps asking
    /// that setting, so a file fetched again is named like the ones it joins.
    /// </summary>
    internal static string[] NamingFor(ResolvedNameStore? names, string? trackKey) =>
        trackKey is not null
        && names?.Read().TryGetValue(trackKey, out var recorded) is true
        && recorded.Language is null
            ? []
            : EnglishNames;

    /// <param name="into">
    /// Where the file lands: the working set for a detection source, the stems output for an
    /// added one.
    /// </param>
    /// <param name="asOffered">The user has taken this file as it comes: an added source (ADR 0128).</param>
    /// <param name="premiumOnly">Premium or nothing whatever the setting or an accepted upload says.</param>
    public async Task<DownloadResult> RunAsync(
        string url,
        string into,
        string format = "flac",
        CancellationToken ct = default,
        bool asOffered = false,
        bool premiumOnly = false
    )
    {
        if (premium?.Holds(url) is true)
            return DownloadResult.Paused(premium.Pause!.Reason);

        var require = premiumOnly || !asOffered && premium?.Requires(url) is true;
        var (result, refusal) = await FetchAsync(url, into, format, require, ct);

        // One more go at once: a session, a track or an upload's Premium can be missing for a moment.
        if (refusal is { Kind: not RefusalKind.Other })
            (result, refusal) = await FetchAsync(url, into, format, require, ct);

        if (refusal is { Kind: RefusalKind.Session, Session: { } fault })
        {
            premium?.Refused(fault);

            return DownloadResult.Paused(fault);
        }

        return result;
    }

    private async Task<(DownloadResult Result, Refusal? Refusal)> FetchAsync(
        string url,
        string into,
        string format,
        bool require,
        CancellationToken ct
    )
    {
        ProcessOutcome outcome;

        try
        {
            outcome = await processes.RunAsync(
                new ProcessRequest(
                    stemforge,
                    [
                        "download",
                        url,
                        "--json",
                        "--format",
                        format,
                        "--output",
                        into,
                        .. require ? ["--require-premium"] : (string[])[],
                        .. NamingFor(names, YouTubeUrl.TryGetVideoId(url, out var id) ? id : null),
                    ]
                ),
                ct
            );
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return (DownloadResult.Failed($"could not run {stemforge}: {ex.Message}"), null);
        }

        // A refusal exits non-zero and says why only in the JSON.
        if (
            require
            && Parse(outcome.StandardOutput)
                is [{ Succeeded: false, PremiumShortfall: true } refused, ..]
        )
            return Refused(refused);

        if (!outcome.Succeeded)
            return (
                DownloadResult.Failed(
                    outcome.LastLine ?? $"stemforge-cli download exited with {outcome.ExitCode}"
                ),
                null
            );

        // A zero exit still has to be checked: the CLI reports per-input failures inside its
        // JSON rather than by failing the whole process.
        var result = Parse(outcome.StandardOutput) switch
        {
            null => DownloadResult.Failed(
                "stemforge-cli download reported success but produced no readable JSON"
            ),
            [{ Succeeded: true, Path: { Length: > 0 } path } row, ..] => DownloadResult.Succeeded(
                path,
                new Acquisition
                {
                    PremiumStatus = Acquisition.StatusFrom(row.PremiumStatus),
                    IsPremium = row.IsPremium is true,
                }
            ) with
            {
                Summary = Summarize(path, row, premium?.Audio is not PremiumAudio.NonPremium),
                Source = row.ExtractorKey is null
                    ? null
                    : new DownloadedSource
                    {
                        ExtractorKey = row.ExtractorKey,
                        Id = row.Id,
                        IsGeneric = row.IsGeneric is true,
                        Uploader = row.Uploader,
                        UploadDate = row.UploadDate,
                        ReleaseYear = row.ReleaseYear,
                        Album = row.Album,
                        AlbumArtist = row.AlbumArtist,
                        TrackNumber = row.TrackNumber,
                    },
            },
            [{ Error: { Length: > 0 } error }, ..] => DownloadResult.Failed(error),
            _ => DownloadResult.Failed("stemforge-cli download failed without saying why"),
        };

        // What the download wrote into the file, so a year typed there later can be told from it.
        if (result is { IsSuccess: true, Path: { } written })
            years?.Wrote([written]);

        return (result, null);
    }

    /// <summary>ADR 0128's table: the session at fault, the upload without Premium, or this track missed.</summary>
    private static (DownloadResult, Refusal) Refused(DownloadOutput row)
    {
        var status = Acquisition.StatusFrom(row.PremiumStatus);
        var error = row.Error ?? "no Premium audio was offered; nothing was downloaded";

        SessionOutcome? fault =
            Enum.TryParse<SessionOutcome>(row.SessionCheck, out var check)
            && check is not (SessionOutcome.Premium or SessionOutcome.Unknown)
                ? check
                : status switch
                {
                    PremiumStatus.AccountNotPremium => SessionOutcome.AccountNotPremium,
                    PremiumStatus.NotSignedIn => SessionOutcome.NotSignedIn,
                    PremiumStatus.CookiesUnreadable => SessionOutcome.CookiesUnreadable,
                    PremiumStatus.SessionUndetermined => SessionOutcome.Undetermined,
                    // With no cookie source StemForge runs no check and has nothing to report.
                    PremiumStatus.NotApplicable when row.SessionCheck is null =>
                        SessionOutcome.NoCookieSource,
                    _ => null,
                };

        if (fault is { } session)
            return (DownloadResult.Failed(error), new(RefusalKind.Session, session));

        if (status is PremiumStatus.NoPremiumLadder or PremiumStatus.SourceHasNoPremiumAudio)
            return (DownloadResult.WithoutPremium(status), new(RefusalKind.Upload));

        var missed =
            row.SessionCheck is nameof(SessionOutcome.Premium)
            || status is PremiumStatus.PremiumNotSelected;

        return (DownloadResult.Failed(error), new(missed ? RefusalKind.Missed : RefusalKind.Other));
    }

    private enum RefusalKind
    {
        Session,
        Upload,
        Missed,
        Other,
    }

    private sealed record Refusal(RefusalKind Kind, SessionOutcome? Session = null);

    private static string Summarize(string path, DownloadOutput row, bool noteSession) =>
        string.Join(
            ' ',
            new[]
            {
                "downloaded",
                Path.GetExtension(path).TrimStart('.'),
                row.BitrateKbps is { } kbps ? $"{kbps:0} kbps" : null,
                row.FormatId is { Length: > 0 } format ? $"(format {format})" : null,
                noteSession ? SessionNote(Acquisition.StatusFrom(row.PremiumStatus)) : null,
            }.Where(part => part is { Length: > 0 })
        );

    /// <summary>What is wrong with the session, for the feed; null when nothing is.</summary>
    private static string? SessionNote(PremiumStatus status) =>
        status switch
        {
            PremiumStatus.AccountNotPremium =>
                "— NOT PREMIUM: the signed-in browser profile's account has no Premium. "
                    + "Check the profile StemForge reads cookies from.",
            PremiumStatus.NotSignedIn =>
                "— NOT SIGNED IN: the cookies carry no YouTube sign-in. Sign in to YouTube in "
                    + "the browser profile StemForge reads cookies from.",
            PremiumStatus.CookiesUnreadable =>
                "— COOKIES UNREADABLE: the browser's cookies could not be read, so YouTube was "
                    + "asked signed out. Check StemForge's cookie source.",
            PremiumStatus.SessionUndetermined =>
                "— SESSION UNKNOWN: YouTube's page no longer says whether the session is signed "
                    + "in. Update StemForge, and until then check the browser's sign-in by hand.",
            PremiumStatus.Unconfirmed =>
                "— PREMIUM UNCONFIRMED: no premium format was offered and the session could not "
                    + "be checked, so the cause is not known. Run stemforge-cli session.",
            _ => null,
        };

    private static List<DownloadOutput>? Parse(string stdout)
    {
        var start = stdout.IndexOf('[');

        if (start < 0)
            return null;

        try
        {
            return JsonSerializer.Deserialize(
                stdout[start..],
                StemForgeJsonContext.Default.ListDownloadOutput
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>How one download turned out.</summary>
public sealed record DownloadResult
{
    public required bool IsSuccess { get; init; }

    /// <summary>Where the audio landed. Null unless it succeeded.</summary>
    public string? Path { get; init; }

    /// <summary>What the download said about its own quality. Null unless it succeeded.</summary>
    public Acquisition? Acquisition { get; init; }

    public string? Error { get; init; }

    /// <summary>Set when a bad session holds this download: it is still owed, and nothing failed.</summary>
    public SessionOutcome? PausedFor { get; init; }

    /// <summary>Set when the upload offers no Premium audio, so nothing was fetched.</summary>
    public PremiumStatus? NoPremium { get; init; }

    /// <summary>What was fetched, in a line for the activity feed (#170). Null unless it succeeded.</summary>
    public string? Summary { get; init; }

    /// <summary>What identifies the source; null when StemForge is too old to say.</summary>
    public DownloadedSource? Source { get; init; }

    public static DownloadResult Succeeded(string path, Acquisition acquisition) =>
        new()
        {
            IsSuccess = true,
            Path = path,
            Acquisition = acquisition,
        };

    public static DownloadResult Failed(string error) => new() { IsSuccess = false, Error = error };

    public static DownloadResult Paused(SessionOutcome reason) =>
        Failed($"YouTube downloads are paused: {Say(reason)}") with
        {
            PausedFor = reason,
        };

    public static DownloadResult WithoutPremium(PremiumStatus status) =>
        Failed("this upload offers no Premium audio; nothing was downloaded") with
        {
            NoPremium = status,
        };

    private static string Say(SessionOutcome reason) =>
        reason switch
        {
            SessionOutcome.AccountNotPremium => "the signed-in account has no Premium",
            SessionOutcome.NotSignedIn => "the browser is not signed in to YouTube",
            SessionOutcome.CookiesUnreadable => "the browser's cookies cannot be read",
            SessionOutcome.NoCookieSource => "no cookie source is set in StemForge",
            SessionOutcome.Undetermined => "it cannot be told whether the session is signed in",
            _ => "the session could not be checked",
        };
}

/// <summary>One element of <c>stemforge-cli download</c>'s <c>--json</c> array.</summary>
internal sealed record DownloadOutput
{
    public bool Succeeded { get; init; }

    public string? Path { get; init; }

    public string? Error { get; init; }

    public bool? IsPremium { get; init; }

    public string? PremiumStatus { get; init; }

    public bool? PremiumShortfall { get; init; }

    public string? SessionCheck { get; init; }

    public string? FormatId { get; init; }

    public double? BitrateKbps { get; init; }

    public string? ExtractorKey { get; init; }

    public string? Id { get; init; }

    public bool? IsGeneric { get; init; }

    public string? Uploader { get; init; }

    public string? UploadDate { get; init; }

    public int? ReleaseYear { get; init; }

    public string? Album { get; init; }

    public string? AlbumArtist { get; init; }

    public int? TrackNumber { get; init; }
}

/// <summary>What <c>stemforge-cli download --json</c> says the source was.</summary>
public sealed record DownloadedSource
{
    /// <summary>yt-dlp's extractor key, such as <c>Soundcloud</c> or <c>Generic</c>.</summary>
    public required string ExtractorKey { get; init; }

    public string? Id { get; init; }

    /// <summary>A direct link to a media file, which yt-dlp reads with its generic extractor.</summary>
    public bool IsGeneric { get; init; }

    public string? Uploader { get; init; }

    public string? UploadDate { get; init; }

    public int? ReleaseYear { get; init; }

    public string? Album { get; init; }

    public string? AlbumArtist { get; init; }

    public int? TrackNumber { get; init; }
}
