using System.Text.Json;
using Crateside.Core.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Orchestration.Verdict;

public abstract record ContributorFetch
{
    private ContributorFetch() { }

    public sealed record Finished(int Fetched) : ContributorFetch;

    /// <summary>A page could not be reached or the site refused; what was fetched before it is kept.</summary>
    public sealed record Stopped(int Fetched, string Reason) : ContributorFetch;
}

/// <summary>What a verdict's basis needs that the runs do not hold: later lookups of its pages and the contributors of a cited TheoryTab, kept beside the runs (ADR 0119).</summary>
public sealed class PageFacts(
    LedgerStore ledger,
    CratesidePaths paths,
    ISourcePages pages,
    TimeProvider clock
)
{
    private const string RefreshOrigin = "refresh";
    private const string WorkingSetOrigin = "working set";
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(1.2);

    /// <summary>Reads the lookups brief 31 made again and those the working set kept into the ledger, once each by track; returns how many tracks were added.</summary>
    public int ImportRefreshed()
    {
        var held = ledger.Query(context =>
            context
                .RefreshedPages.AsNoTracking()
                .Select(row => new { row.TrackKey, row.Origin })
                .AsEnumerable()
                .Select(row => (row.TrackKey, row.Origin))
                .ToHashSet()
        );
        List<RefreshedPageRow> rows = [];

        if (File.Exists(paths.PageRefreshFile))
        {
            foreach (
                var line in File.ReadLines(paths.PageRefreshFile).Where(line => line.Length > 0)
            )
            {
                var refreshed = JsonSerializer.Deserialize(
                    line,
                    PageRefreshJsonContext.Default.RefreshedPages
                );

                if (refreshed is not null && !held.Contains((refreshed.TrackKey, RefreshOrigin)))
                    rows.Add(
                        new()
                        {
                            TrackKey = refreshed.TrackKey,
                            Origin = RefreshOrigin,
                            At = refreshed.At,
                            Lookups = JsonSerializer.Serialize(
                                refreshed.Lookups,
                                SiteLookupJsonContext.Default.IReadOnlyListSiteLookup
                            ),
                            Cited = JsonSerializer.Serialize(
                                refreshed.Cited,
                                SiteLookupJsonContext.Default.IReadOnlyListFetchedPage
                            ),
                        }
                    );
            }
        }

        if (Directory.Exists(paths.WorkingFolder))
        {
            foreach (
                var folder in Directory
                    .EnumerateDirectories(paths.WorkingFolder)
                    .Where(folder =>
                        File.Exists(Path.Combine(folder, PageLookups.SourcesFileName))
                        && !held.Contains((Path.GetFileName(folder), WorkingSetOrigin))
                    )
            )
            {
                var file = Path.Combine(folder, PageLookups.SourcesFileName);

                try
                {
                    rows.Add(
                        new()
                        {
                            TrackKey = Path.GetFileName(folder),
                            Origin = WorkingSetOrigin,
                            At = File.GetLastWriteTimeUtc(file),
                            Lookups = File.ReadAllText(file),
                        }
                    );
                }
                catch (IOException) { }
            }
        }

        if (rows.Count is 0)
            return 0;

        ledger.Save(context => context.RefreshedPages.AddRange(rows));
        ledger.Invalidate();

        return rows.Count;
    }

    /// <summary>The Hooktheory pages some latest verdict cites or finds whose contributors nothing holds yet.</summary>
    public IReadOnlyList<string> PagesNeedingContributors()
    {
        var asked = ledger.Query(context =>
            context
                .PageContributors.AsNoTracking()
                .Select(row => row.Url)
                .AsEnumerable()
                .Select(VerdictBasisReader.Normal)
                .ToHashSet()
        );

        return
        [
            .. ledger
                .Read()
                .Latest.Where(run => run.Basis is not null)
                .SelectMany(run => run.Basis!.Pages)
                .Where(page => page is { Site: "Hooktheory", Contributors: null })
                .Select(page => page.Url)
                .DistinctBy(VerdictBasisReader.Normal)
                .Where(url => !asked.Contains(VerdictBasisReader.Normal(url))),
        ];
    }

    /// <summary>Fetches each such page once, a request every 1.2 seconds, stopping at the first refusal or unreachable site; a page that is not a TheoryTab is recorded as having none.</summary>
    public async Task<ContributorFetch> FetchContributorsAsync(CancellationToken ct = default)
    {
        var fetched = 0;

        foreach (var url in PagesNeedingContributors())
        {
            int? count;

            switch (await pages.FetchPageAsync(url, ct))
            {
                case PageFetch.Found(var page):
                    count = page.Tab?.Contributors.Count;
                    break;
                case PageFetch.Refused(var message) when message.Contains("could not be reached"):
                    return new ContributorFetch.Stopped(fetched, message);
                default:
                    count = null;
                    break;
            }

            ledger.Save(context =>
                context.Upsert(
                    context.PageContributors,
                    row => row.Url == url,
                    new PageContributorRow
                    {
                        Url = url,
                        Contributors = count,
                        FetchedAt = clock.GetUtcNow(),
                    }
                )
            );
            ledger.Invalidate();
            fetched++;

            await Task.Delay(Gap, clock, ct);
        }

        return new ContributorFetch.Finished(fetched);
    }
}
