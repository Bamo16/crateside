using System.Text.Json;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Ledger;

/// <summary>A page as it was read at one time; an untimed one predates timed readings and is ordered by what held it (ADR 0132).</summary>
public sealed record PageReading(DateTimeOffset At, FetchedPage Page)
{
    public bool IsTimed => Page.ReadAt is not null;
}

/// <summary>One reading as the basis lists it: when, the page's last edit and by whom, and the keys it stated.</summary>
public sealed record ReadingSummary(
    DateTimeOffset At,
    bool IsTimed,
    DateTimeOffset? EditedAt,
    string? Editor,
    IReadOnlyList<PageKey> Keys
)
{
    internal static ReadingSummary Of(PageReading reading) =>
        new(
            reading.At,
            reading.IsTimed,
            reading.Page.Tab?.LastEdited,
            reading.Page.Tab?.LastEditor,
            reading.Page.Keys
        );
}

/// <summary>Every reading held of every page, oldest first, by normalized address.</summary>
internal sealed class PageTimeline
{
    private readonly Dictionary<string, List<PageReading>> _pages = [];

    public IReadOnlyList<PageReading> Of(string url) =>
        _pages.GetValueOrDefault(VerdictBasisReader.Normal(url)) ?? [];

    /// <summary>The newest reading of the page as it stood at <paramref name="when"/>: read by then, or last edited by then.</summary>
    public PageReading? At(string url, DateTimeOffset when) =>
        Of(url)
            .LastOrDefault(reading => reading.At <= when || reading.Page.Tab?.LastEdited <= when);

    /// <param name="runs">Each run's time and lookups.</param>
    public static PageTimeline Read(
        LedgerContext context,
        IEnumerable<(DateTimeOffset At, IReadOnlyList<SiteLookup> Lookups)> runs
    )
    {
        var held = new List<PageReading>();

        void Add(FetchedPage page, DateTimeOffset holder)
        {
            // A copy whose keys were moved for a related recording is not what the page states.
            if (page.Keys.Count > 0 && page.Shifted is null)
                held.Add(new(page.ReadAt ?? holder, page));
        }

        // A later run may carry a kept lookup, so an identical untimed copy is the earlier reading.
        var carried = new HashSet<string>();

        foreach (var (at, lookups) in runs.OrderBy(run => run.At))
        {
            foreach (var page in lookups.SelectMany(PagesOf))
            {
                if (page.ReadAt is not null || carried.Add(SameReading(page)))
                    Add(page, at);
            }
        }

        foreach (var row in context.PageReadings.AsNoTracking().AsEnumerable())
        {
            if (
                JsonSerializer.Deserialize(row.Page, SiteLookupJsonContext.Default.FetchedPage) is
                { } page
            )
                Add(page, row.At);
        }

        foreach (var row in context.RefreshedPages.AsNoTracking().AsEnumerable())
        {
            foreach (
                var page in VerdictBasisReader
                    .ReadLookups(row.Lookups)
                    .SelectMany(PagesOf)
                    .Concat(
                        JsonSerializer.Deserialize(
                            row.Cited,
                            SiteLookupJsonContext.Default.IReadOnlyListFetchedPage
                        ) ?? []
                    )
            )
                Add(page, row.At);
        }

        foreach (var choice in context.PageChoices.AsNoTracking().AsEnumerable())
        {
            if (
                JsonSerializer.Deserialize(choice.Page, DecisionJsonContext.Default.FetchedPage) is
                { } page
            )
                Add(page, choice.At);
        }

        var timeline = new PageTimeline();

        foreach (
            var reading in held.OrderBy(reading => reading.IsTimed).ThenBy(reading => reading.At)
        )
        {
            var url = VerdictBasisReader.Normal(reading.Page.Url);

            if (!timeline._pages.TryGetValue(url, out var readings))
                timeline._pages[url] = readings = [];

            readings.Add(reading);
        }

        return timeline;
    }

    private static IEnumerable<FetchedPage> PagesOf(SiteLookup lookup) =>
        lookup.Pages.Concat(lookup.Candidates ?? []);

    private static string SameReading(FetchedPage page) =>
        $"{VerdictBasisReader.Normal(page.Url)}|{string.Join(';', page.Keys.Select(key => $"{key.Section}={key.Key}"))}";
}
