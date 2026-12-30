using System.Text.Json;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Core.Orchestration.Download;

/// <summary>
/// What an upload offers, asked with <c>--list-formats</c> before any audio is fetched (ADR 0019).
/// </summary>
public sealed class SourceProbe(
    IProcessRunner processes,
    string stemforge = "stemforge-cli",
    PremiumSession? premium = null
)
{
    /// <summary>
    /// What the upload is and what it would arrive as. Never throws: a private, removed or
    /// unavailable video is an answer.
    /// </summary>
    /// <summary>
    /// The probe an add makes: a bad session found at the press begins the download pause and says
    /// so, and the next press adds what then waits with the rest.
    /// </summary>
    public async Task<ProbedSource> ReadForAddAsync(string url, CancellationToken ct = default)
    {
        var probed = await ReadAsync(url, ct);

        if (premium is null || premium.Pause is not null || probed.SessionFault is null)
            return probed;

        // Once more, since a session can be missing for a moment.
        probed = await ReadAsync(url, ct);

        if (probed.SessionFault is not { } fault)
            return probed;

        premium.Refused(fault);

        return ProbedSource.Unreadable(
            $"YouTube downloads are paused: {SessionWords.Short(fault)}. Add it again and it waits with the others."
        ) with
        {
            BeganPause = true,
        };
    }

    /// <summary>Whether downloads are paused, so an upload's shortfall cannot be asked about.</summary>
    public bool IsPaused => premium?.Pause is not null;

    public async Task<ProbedSource> ReadAsync(string url, CancellationToken ct = default)
    {
        ProcessOutcome outcome;

        try
        {
            outcome = await processes.RunAsync(
                new ProcessRequest(
                    stemforge,
                    ["download", url, "--list-formats", "--json", .. DownloadRunner.EnglishNames]
                )
                {
                    Timeout = ProcessRequest.QueryTimeout,
                },
                ct
            );
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return ProbedSource.Unreadable($"could not run {stemforge}: {ex.Message}");
        }

        // A non-zero exit means some or all inputs failed, which the JSON itself describes.
        return Parse(outcome.StandardOutput) switch
        {
            [{ Succeeded: true } row, ..] => new ProbedSource
            {
                Title = row.DisplayTitle ?? row.Title,
                BaseName = row.BaseName,
                Best =
                    row.Formats?.FirstOrDefault(format => format.IsAutoSelected)
                    ?? row.Formats?.FirstOrDefault(),
                SessionFault =
                    premium?.Audio is PremiumAudio.Premium
                        ? FaultOf(Acquisition.StatusFrom(row.PremiumStatus))
                        : null,
                // Never the upload's fault when the session is, and nothing to say with Non-premium.
                FallsShort =
                    row.PremiumShortfall is true
                    && premium?.Audio is not PremiumAudio.NonPremium
                    && Acquisition.StatusFrom(row.PremiumStatus)
                        is not (
                            PremiumStatus.AccountNotPremium
                            or PremiumStatus.NotSignedIn
                            or PremiumStatus.CookiesUnreadable
                            or PremiumStatus.SessionUndetermined
                            or PremiumStatus.Unconfirmed
                        ),
            },
            [{ Error: { Length: > 0 } error }, ..] => ProbedSource.Unreadable(error),
            _ => ProbedSource.Unreadable("that upload could not be read"),
        };
    }

    private static SessionOutcome? FaultOf(PremiumStatus status) =>
        status switch
        {
            PremiumStatus.AccountNotPremium => SessionOutcome.AccountNotPremium,
            PremiumStatus.NotSignedIn => SessionOutcome.NotSignedIn,
            PremiumStatus.CookiesUnreadable => SessionOutcome.CookiesUnreadable,
            PremiumStatus.SessionUndetermined => SessionOutcome.Undetermined,
            _ => null,
        };

    private static List<ProbeOutput>? Parse(string stdout)
    {
        var start = stdout.IndexOf('[');

        if (start < 0)
            return null;

        try
        {
            return JsonSerializer.Deserialize(
                stdout[start..],
                StemForgeJsonContext.Default.ListProbeOutput
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>What an upload turned out to be, before anything was fetched.</summary>
public sealed record ProbedSource
{
    public string? Title { get; init; }

    /// <summary>The filename StemForge would give it, which a rename starts from.</summary>
    public string? BaseName { get; init; }

    /// <summary>The format a download would take, which is what the warning is about.</summary>
    public AudioFormat? Best { get; init; }

    /// <summary>No premium format was offered, so this is as good as the upload gets.</summary>
    public bool FallsShort { get; init; }

    /// <summary>What is wrong with the YouTube session, which says nothing about the upload.</summary>
    public SessionOutcome? SessionFault { get; init; }

    public string? Problem { get; init; }

    public bool BeganPause { get; init; }

    public bool IsReadable => Problem is null;

    /// <summary>The quality, in the words the user needs to decide.</summary>
    public string Quality =>
        Best is { } format
            ? $"{format.Codec} at {format.BitrateKbps:N0} kbps"
            : "an unknown format";

    public static ProbedSource Unreadable(string problem) => new() { Problem = problem };
}

/// <summary>One format an upload offers.</summary>
public sealed record AudioFormat
{
    public string? Codec { get; init; }

    public double BitrateKbps { get; init; }

    public bool IsPremium { get; init; }

    public bool IsAutoSelected { get; init; }
}

/// <summary>One element of <c>download --list-formats --json</c>.</summary>
internal sealed record ProbeOutput
{
    public bool Succeeded { get; init; }

    public string? Title { get; init; }

    public string? DisplayTitle { get; init; }

    public string? BaseName { get; init; }

    public bool? PremiumShortfall { get; init; }

    public string? PremiumStatus { get; init; }

    public IReadOnlyList<AudioFormat>? Formats { get; init; }

    public string? Error { get; init; }
}
