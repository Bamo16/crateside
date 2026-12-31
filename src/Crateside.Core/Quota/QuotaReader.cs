using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Crateside.Core.Quota;

/// <summary>Reads the user's Claude usage windows.</summary>
public interface IQuotaReader
{
    /// <summary>The current windows, or <see cref="QuotaSnapshot.Unknown"/> if they cannot be read.</summary>
    Task<QuotaSnapshot> ReadAsync(CancellationToken ct = default);

    /// <summary>The reading already held, without asking for one; for what a page draws first.</summary>
    QuotaSnapshot Held => QuotaSnapshot.Unknown;

    /// <summary>
    /// Asks for a fresh reading even if the shared one is still young. A reader that cannot tell
    /// the difference just reads.
    /// </summary>
    Task<QuotaSnapshot> RefreshAsync(CancellationToken ct = default) => ReadAsync(ct);
}

/// <summary>
/// Reads the user's five-hour Claude window from Anthropic's usage endpoint, which is undocumented.
/// The endpoint refuses callers that ask too often, and Claude Code's hooks ask it too, so the
/// reading lives in a file they share (<c>~/.claude/usage/state.json</c>, #252): used while under
/// five minutes old, fetched under a lock when older, and after a refusal left alone for five more.
/// </summary>
public sealed class QuotaReader(
    IHttpClientFactory clients,
    CratesidePaths paths,
    ILogger<QuotaReader>? log = null
) : IQuotaReader
{
    public const string ClientName = "anthropic-usage";

    /// <summary>How long a reading is used as it is before the endpoint is asked again.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(2);

    /// <summary>How long nobody asks again after a refused or failed read.</summary>
    public static readonly TimeSpan BackOff = TimeSpan.FromMinutes(5);

    /// <summary>The shortest gap between two forced reads (the dashboard's refresh button).</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(1);

    private const string UsagePath = "/api/oauth/usage";

    /// <summary>The beta opt-in the endpoint requires.</summary>
    private const string BetaHeader = "oauth-2025-04-20";

    private readonly SemaphoreSlim _fetching = new(1, 1);

    /// <summary>Where Claude Code keeps its credentials. Settable so a test needs no real one.</summary>
    public string CredentialsPath { get; init; } = paths.ClaudeCredentialsFile;

    /// <summary>The file crateside and the Claude Code hooks share their reading in.</summary>
    public string StatePath { get; init; } = paths.ClaudeUsageFile;

    public TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>One line per real fetch goes here.</summary>
    public ILogger? Log { get; set; } = log;

    /// <summary>
    /// The current window, or <see cref="QuotaSnapshot.Unknown"/> — never an exception — if it
    /// cannot be read.
    /// </summary>
    public Task<QuotaSnapshot> ReadAsync(CancellationToken ct = default) => Read(false, ct);

    public QuotaSnapshot Held => Load().Snapshot;

    public Task<QuotaSnapshot> RefreshAsync(CancellationToken ct = default) => Read(true, ct);

    private async Task<QuotaSnapshot> Read(bool force, CancellationToken ct)
    {
        var shared = Load();

        if (!Due(shared, force))
            return shared.Snapshot;

        try
        {
            await _fetching.WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return shared.Snapshot;
        }

        try
        {
            // Whoever held the lock may just have fetched for us.
            shared = Load();

            return Due(shared, force) ? await Fetch(shared, ct) : shared.Snapshot;
        }
        finally
        {
            _fetching.Release();
        }
    }

    /// <summary>Whether the endpoint should be asked: not while a reading or a refusal is young.</summary>
    private bool Due(SharedReading shared, bool force)
    {
        var now = Clock.GetUtcNow();

        if (shared.FailedAt is { } failed && now - failed < BackOff)
            return false;

        if (force)
            return shared.Attempted is not { } last || now - last >= RefreshEvery;

        // A file that holds no windows is as good as none, however new it says it is.
        return shared.Snapshot is not { IsKnown: true, ReadAt: { } read } || now - read >= FreshFor;
    }

    private async Task<QuotaSnapshot> Fetch(SharedReading shared, CancellationToken ct)
    {
        if (ReadCredential() is not { Token.Length: > 0 } credential)
            return shared.Snapshot;

        if (credential.ExpiresAt is { } expires && expires <= Clock.GetUtcNow())
            return Stale(shared, "token expired");

        string? error;
        JsonObject? limits = null;
        QuotaSnapshot? read = null;

        try
        {
            var response = await Send(credential.Token, ct);

            // Claude Code refreshes the file on its own: read it again once before giving up.
            if (
                response.Status == 401
                && ReadCredential() is { Token.Length: > 0 } renewed
                && renewed.Token != credential.Token
            )
                response = await Send(renewed.Token, ct);

            if (response.Status is < 200 or > 299)
            {
                error = $"usage http {response.Status}";
            }
            else
            {
                read = Parse(response.Payload);
                limits = JsonNode.Parse(response.Payload) as JsonObject;
                error = read.IsKnown ? null : "usage unreadable";
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return shared.Snapshot;
        }
        catch (Exception ex)
            when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            error = ex is TaskCanceledException ? "usage timed out" : "usage request failed";
        }

        var now = Clock.GetUtcNow();

        if (error is null && read is not null && limits is not null)
        {
            Save(SharedReading.ToFile(read, limits, now));
            Log?.LogInformation(
                "Claude usage fetched: 5-hour {Session}%, weekly {Weekly}%",
                read.Utilization,
                read.WeeklyUtilization
            );

            return read with
            {
                ReadAt = now,
            };
        }

        Save(shared.WithFailure(error ?? "usage unreadable", now));
        Log?.LogWarning("Claude usage fetch refused: {Error}", error);

        return shared.Snapshot with
        {
            FailedAt = now,
            Error = error,
        };
    }

    private async Task<(int Status, string Payload)> Send(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UsagePath);

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("anthropic-beta", BetaHeader);

        using var response = await clients.CreateClient(ClientName).SendAsync(request, ct);

        return (
            (int)response.StatusCode,
            response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : ""
        );
    }

    /// <summary>The last known windows as stale, logging a reason only when it is a new one.</summary>
    private QuotaSnapshot Stale(SharedReading shared, string error)
    {
        var now = Clock.GetUtcNow();

        Save(shared.WithFailure(error, now));

        if (shared.Snapshot.Error != error)
            Log?.LogWarning("Claude usage not fetched: {Error}", error);

        return shared.Snapshot with
        {
            FailedAt = now,
            Error = error,
        };
    }

    private SharedReading Load()
    {
        try
        {
            return File.Exists(StatePath)
                ? SharedReading.FromFile(JsonNode.Parse(File.ReadAllText(StatePath)) as JsonObject)
                : SharedReading.Empty;
        }
        catch (Exception ex)
            when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return SharedReading.Empty;
        }
    }

    /// <summary>Writes whole and moves into place, so the hook never reads half a file.</summary>
    private void Save(JsonObject file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);

            var temp = $"{StatePath}.{Environment.ProcessId}.tmp";

            File.WriteAllText(
                temp,
                file.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
            );
            File.Move(temp, StatePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log?.LogWarning("Claude usage state not saved: {Message}", ex.Message);
        }
    }

    /// <summary>
    /// Picks the windows out of a payload whose shape is not promised: <c>five_hour</c> first,
    /// then the <c>session</c> entry of <c>limits</c>; <c>seven_day</c>, then <c>weekly_all</c>.
    /// </summary>
    internal static QuotaSnapshot Parse(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            var session =
                root.TryGetProperty("five_hour", out var window)
                && Percentage(window, "utilization") is { } utilization
                    ? new QuotaSnapshot
                    {
                        Utilization = utilization,
                        ResetsAt = ResetTimeOf(window),
                    }
                    : Limit(root, "session");
            var weekly =
                root.TryGetProperty("seven_day", out var week)
                && Percentage(week, "utilization") is { } used
                    ? new QuotaSnapshot { Utilization = used, ResetsAt = ResetTimeOf(week) }
                    : Limit(root, "weekly_all");

            return session with
            {
                WeeklyUtilization = weekly.Utilization,
                WeeklyResetsAt = weekly.ResetsAt,
            };
        }
        catch (JsonException)
        {
            return QuotaSnapshot.Unknown;
        }
    }

    /// <summary>
    /// A window as <c>limits</c> spells it, if it is there. A fallback only: its <c>percent</c>
    /// is a coarser reading than <c>utilization</c>.
    /// </summary>
    private static QuotaSnapshot Limit(JsonElement root, string wanted)
    {
        if (
            !root.TryGetProperty("limits", out var limits)
            || limits.ValueKind is not JsonValueKind.Array
        )
            return QuotaSnapshot.Unknown;

        foreach (var limit in limits.EnumerateArray())
        {
            if (
                limit.ValueKind is JsonValueKind.Object
                && limit.TryGetProperty("kind", out var kind)
                && kind.ValueKind is JsonValueKind.String
                && kind.GetString() == wanted
                && Percentage(limit, "percent") is { } percent
            )
                return new QuotaSnapshot { Utilization = percent, ResetsAt = ResetTimeOf(limit) };
        }

        return QuotaSnapshot.Unknown;
    }

    /// <summary>A number on 0–100, or null where there is not one (a window can itself be null).</summary>
    private static double? Percentage(JsonElement element, string name) =>
        element.ValueKind is JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.Number
            ? value.GetDouble()
            : null;

    /// <summary>When the window rolls over: ISO-8601 with an offset, or Unix seconds.</summary>
    private static DateTimeOffset? ResetTimeOf(JsonElement window) =>
        window.ValueKind is JsonValueKind.Object
        && window.TryGetProperty("resets_at", out var resets)
            ? resets.ValueKind switch
            {
                JsonValueKind.String when DateTimeOffset.TryParse(resets.GetString(), out var at) =>
                    at,
                JsonValueKind.Number => DateTimeOffset.FromUnixTimeSeconds(resets.GetInt64()),
                _ => null,
            }
            : null;

    /// <summary>
    /// The OAuth access token and its expiry from the Claude Code credentials file, which is only
    /// ever read. Plaintext on Windows.
    /// </summary>
    private Credential? ReadCredential()
    {
        try
        {
            if (!File.Exists(CredentialsPath))
                return null;

            using var document = JsonDocument.Parse(File.ReadAllText(CredentialsPath));

            if (
                !document.RootElement.TryGetProperty("claudeAiOauth", out var oauth)
                || !oauth.TryGetProperty("accessToken", out var token)
                || token.GetString() is not { } text
            )
                return null;

            DateTimeOffset? expires =
                oauth.TryGetProperty("expiresAt", out var at)
                && at.ValueKind is JsonValueKind.Number
                && at.TryGetInt64(out var millis)
                    ? DateTimeOffset.FromUnixTimeMilliseconds(millis)
                    : null;

            return new Credential(text, expires);
        }
        catch (Exception ex)
            when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record Credential(string Token, DateTimeOffset? ExpiresAt);
}

/// <summary>
/// The five-hour and weekly windows as last read, or nothing at all. The only error text is the short
/// reason the last read was refused (<c>usage http 429</c>), never anything from the credential.
/// </summary>
public sealed record QuotaSnapshot
{
    /// <summary>How much of the window is spent, as a percentage on 0–100 (22.0 meaning 22%).</summary>
    public double? Utilization { get; init; }

    /// <summary>When the window rolls over.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>How much of the weekly limit is spent, on the same scale as <see cref="Utilization"/>.</summary>
    public double? WeeklyUtilization { get; init; }

    public DateTimeOffset? WeeklyResetsAt { get; init; }

    /// <summary>Whether there is anything to show. False is an ordinary state, not a failure.</summary>
    public bool IsKnown => Utilization is not null;

    /// <summary>When these numbers were fetched, by whoever fetched them (crateside or a hook).</summary>
    public DateTimeOffset? ReadAt { get; init; }

    /// <summary>When the last read was refused or failed, if it was, with <see cref="Error"/>.</summary>
    public DateTimeOffset? FailedAt { get; init; }

    public string? Error { get; init; }

    /// <summary>Whether the last attempt to read failed, so the numbers are the last good ones.</summary>
    public bool Refused => FailedAt is { } failed && (ReadAt is not { } read || failed > read);

    public static QuotaSnapshot Unknown { get; } = new();
}

/// <summary>
/// The shared state file as the Claude Code hook writes it (<c>usage.mjs</c>): <c>fetched_at</c>,
/// <c>session</c> and <c>weekly</c> as the endpoint's limit entries, <c>week_started_at</c>,
/// <c>scoped</c>, and after a refusal <c>error</c> and <c>failed_at</c>. Kept as the raw object so
/// whatever the hook adds survives crateside's own writes.
/// </summary>
internal sealed record SharedReading(QuotaSnapshot Snapshot, JsonObject? Raw)
{
    public static SharedReading Empty { get; } = new(QuotaSnapshot.Unknown, null);

    public DateTimeOffset? FailedAt => Snapshot.FailedAt;

    /// <summary>The last time anyone asked the endpoint, answered or not.</summary>
    public DateTimeOffset? Attempted =>
        Snapshot.ReadAt is { } read && Snapshot.FailedAt is { } failed
            ? (read > failed ? read : failed)
            : Snapshot.ReadAt ?? Snapshot.FailedAt;

    public static SharedReading FromFile(JsonObject? file)
    {
        if (file is null)
            return Empty;

        var session = file["session"] as JsonObject;
        var weekly = file["weekly"] as JsonObject;

        return new SharedReading(
            new QuotaSnapshot
            {
                Utilization = Percent(session),
                ResetsAt = Time(session?["resets_at"]),
                WeeklyUtilization = Percent(weekly),
                WeeklyResetsAt = Time(weekly?["resets_at"]),
                ReadAt = Time(file["fetched_at"]),
                FailedAt = Time(file["failed_at"]),
                Error = file["error"] is JsonValue v && v.TryGetValue<string>(out var e) ? e : null,
            },
            file
        );
    }

    /// <summary>What a successful read leaves in the file: the hook's own shape, nothing dropped.</summary>
    public static JsonObject ToFile(QuotaSnapshot read, JsonObject payload, DateTimeOffset now)
    {
        var limits = payload["limits"] as JsonArray;

        JsonObject? Limit(string kind) =>
            limits?.OfType<JsonObject>().FirstOrDefault(l => KindOf(l) == kind);

        return new JsonObject
        {
            ["fetched_at"] = Stamp(now),
            ["session"] = Window(Limit("session"), "session", read.Utilization, read.ResetsAt),
            ["weekly"] = Window(
                Limit("weekly_all"),
                "weekly",
                read.WeeklyUtilization,
                read.WeeklyResetsAt
            ),
            ["week_started_at"] = (payload["seven_day_breakdown"] as JsonObject)?[
                "window_started_at"
            ]?.DeepClone(),
            ["scoped"] = new JsonArray(
                (limits?.OfType<JsonObject>() ?? [])
                    .Where(l => KindOf(l) == "weekly_scoped")
                    .Select(l =>
                        (JsonNode)
                            new JsonObject
                            {
                                ["name"] =
                                    ((l["scope"] as JsonObject)?["model"] as JsonObject)?[
                                        "display_name"
                                    ]?.DeepClone() ?? "scoped",
                                ["percent"] = l["percent"]?.DeepClone(),
                                ["resets_at"] = l["resets_at"]?.DeepClone(),
                            }
                    )
                    .ToArray()
            ),
        };
    }

    /// <summary>The file after a refused read: the last good numbers, plus why and when.</summary>
    public JsonObject WithFailure(string error, DateTimeOffset now)
    {
        var file = (Raw?.DeepClone() as JsonObject) ?? new JsonObject();

        file["error"] = error;
        file["failed_at"] = Stamp(now);

        return file;
    }

    private static string? KindOf(JsonObject limit) =>
        limit["kind"] is JsonValue v && v.TryGetValue<string>(out var kind) ? kind : null;

    private static JsonObject Window(
        JsonObject? entry,
        string group,
        double? precise,
        DateTimeOffset? resets
    )
    {
        var window =
            entry?.DeepClone() as JsonObject
            ?? new JsonObject
            {
                ["kind"] = group == "weekly" ? "weekly_all" : group,
                ["group"] = group,
            };

        if (precise is { } value)
        {
            window["percent"] ??= (int)Math.Round(value);
            window["percent_precise"] = value;
        }

        if (window["resets_at"] is null && resets is { } at)
            window["resets_at"] = at.ToString(
                "o",
                System.Globalization.CultureInfo.InvariantCulture
            );

        return window;
    }

    /// <summary>JavaScript's <c>toISOString()</c>, which the hook parses with <c>Date.parse</c>.</summary>
    private static string Stamp(DateTimeOffset at) =>
        at.UtcDateTime.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
            System.Globalization.CultureInfo.InvariantCulture
        );

    private static double? Percent(JsonObject? window) =>
        Number(window?["percent_precise"]) ?? Number(window?["percent"]);

    private static double? Number(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<double>(out var number) ? number : null;

    private static DateTimeOffset? Time(JsonNode? node) =>
        node is JsonValue v
        && v.TryGetValue<string>(out var text)
        && DateTimeOffset.TryParse(
            text,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out var at
        )
            ? at
            : null;
}
