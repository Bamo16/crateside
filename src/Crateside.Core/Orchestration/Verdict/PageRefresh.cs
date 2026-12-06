using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Crateside.Core.Orchestration.Verdict;

/// <summary>A judged track to look up again, by the ledger's names, with the Hooktheory pages it cites whose contributors are not stored.</summary>
public sealed record PageRefreshTarget(string TrackKey, string Artist, string Title)
{
    public IReadOnlyList<string> Pages { get; init; } = [];
}

/// <summary>What looking a track up again found, kept beside the runs as one JSON line; no run is written (brief 31, #214).</summary>
public sealed record RefreshedPages(
    string TrackKey,
    DateTimeOffset At,
    IReadOnlyList<SiteLookup> Lookups
)
{
    /// <summary>Cited pages the lookup did not find again, each fetched by its address.</summary>
    public IReadOnlyList<FetchedPage> Cited { get; init; } = [];
}

public abstract record PageRefreshOutcome
{
    private PageRefreshOutcome() { }

    public sealed record Finished(int Refreshed) : PageRefreshOutcome;

    /// <summary>A site could not be reached or refused; the track named was not kept.</summary>
    public sealed record Stopped(int Refreshed, string TrackKey, string Error) : PageRefreshOutcome;
}

/// <summary>Looks judged tracks' pages up again, once each, appending each result to a JSON Lines file and skipping tracks it already holds (brief 31, #214).</summary>
public sealed class PageRefresh(ISourcePages pages, HostSpacing spacing, TimeProvider clock)
{
    /// <summary>Stops at the first site that could not be reached or refused a request, so a rate limit is never pushed through.</summary>
    public async Task<PageRefreshOutcome> RunAsync(
        IReadOnlyList<PageRefreshTarget> targets,
        string outPath,
        CancellationToken ct = default
    )
    {
        var held = Held(outPath);
        var refreshed = 0;

        foreach (var target in targets.Where(target => !held.Contains(target.TrackKey)))
        {
            var lookups = await pages.FetchAsync(target.Artist, target.Title, [], null, ct);

            if (lookups.FirstOrDefault(site => site.Status is LookupStatus.Unreachable) is { } down)
                return new PageRefreshOutcome.Stopped(
                    refreshed,
                    target.TrackKey,
                    $"{down.Site}: {down.Error}"
                );

            var found = lookups
                .SelectMany(site => site.Pages)
                .Select(page => page.Url)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            List<FetchedPage> cited = [];

            foreach (var url in target.Pages.Where(url => !found.Contains(url)))
            {
                switch (await pages.FetchPageAsync(url, ct))
                {
                    case PageFetch.Found(var page):
                        cited.Add(page);
                        break;
                    case PageFetch.Refused(var message)
                        when message.Contains("could not be reached"):
                        return new PageRefreshOutcome.Stopped(refreshed, target.TrackKey, message);
                }
            }

            if (spacing.Refusal is { } refusal)
                return new PageRefreshOutcome.Stopped(refreshed, target.TrackKey, refusal);

            var line = JsonSerializer.Serialize(
                new RefreshedPages(target.TrackKey, clock.GetUtcNow(), lookups) { Cited = cited },
                PageRefreshJsonContext.Default.RefreshedPages
            );
            await File.AppendAllTextAsync(outPath, $"{line}\n", ct);
            refreshed++;
        }

        return new PageRefreshOutcome.Finished(refreshed);
    }

    public static IReadOnlyList<PageRefreshTarget> ReadTargets(string path) =>
        PageRefreshJsonContext.Default.IReadOnlyListPageRefreshTarget.ReadFileOrDefault(path) ?? [];

    private static HashSet<string> Held(string outPath) =>
        File.Exists(outPath)
            ?
            [
                .. File.ReadLines(outPath)
                    .Where(line => line.Length > 0)
                    .Select(line =>
                        JsonSerializer.Deserialize(
                            line,
                            PageRefreshJsonContext.Default.RefreshedPages
                        )
                    )
                    .OfType<RefreshedPages>()
                    .Select(held => held.TrackKey),
            ]
            : [];
}

/// <summary>Spaces requests to each host by a gap, and remembers the first answer that says to back off (a 403, a 429 or a server error).</summary>
public sealed class HostSpacing(TimeProvider clock, TimeSpan gap) : DelegatingHandler
{
    private readonly Dictionary<string, DateTimeOffset> _next = [];

    private readonly Lock _gate = new();

    public string? Refusal { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var host = request.RequestUri?.Host ?? string.Empty;
        TimeSpan wait;

        lock (_gate)
        {
            var now = clock.GetUtcNow();
            var start = _next.GetValueOrDefault(host) is var next && next > now ? next : now;
            _next[host] = start + gap;
            wait = start - now;
        }

        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, clock, cancellationToken);

        var response = await base.SendAsync(request, cancellationToken);

        if (
            response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden
            || (int)response.StatusCode >= 500
        )
            Refusal ??= $"{host} answered {(int)response.StatusCode} {response.ReasonPhrase}";

        return response;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true
)]
[JsonSerializable(typeof(RefreshedPages))]
[JsonSerializable(typeof(IReadOnlyList<PageRefreshTarget>))]
internal sealed partial class PageRefreshJsonContext : JsonSerializerContext { }
