using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;

namespace Crateside.Components;

/// <summary>Where one page stands for a track, which decides what its row says and offers.</summary>
public enum PageRowState
{
    Counted,
    Added,
    Promoted,
    Proposed,
    Related,
    Candidate,
    Rejected,
    Shown,
}

/// <summary>One page under Track details' Pages: what the lookup found, what the verdict counts, or both.</summary>
public sealed record PageRow(string Url, string Site, PageRowState State)
{
    /// <summary>The page as the lookup holds it; null for one only the judge cited.</summary>
    public FetchedPage? Looked { get; init; }

    public BasisPage? Basis { get; init; }

    public EvidenceSource? Source { get; init; }

    public string Address => BasisPage.AddressOf(Url);

    public string Anchor => AnchorOf(Url);

    public string? Heading => Looked?.Heading ?? Basis?.Heading;

    public bool IsCounted =>
        State
            is PageRowState.Counted
                or PageRowState.Added
                or PageRowState.Promoted
                or PageRowState.Related;

    public static string AnchorOf(string url) =>
        "page-"
        + string.Concat(
            BasisPage.AddressOf(url).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')
        );
}

/// <summary>Joins the lookup's pages, the verdict's and the judge's sources into one row for each address.</summary>
public static class PageRows
{
    private static readonly string[] CountedSites = ["Hooktheory", "Musicnotes"];

    public static IReadOnlyList<PageRow> Of(
        IReadOnlyList<SiteLookup> lookups,
        VerdictBasis? basis,
        IReadOnlyList<EvidenceSource> sources
    )
    {
        var rows = new List<PageRow>();
        var held = new HashSet<string>();
        var cited = sources
            .Where(source => source is { Url.Length: > 0, Kind: not SourceKind.Ear })
            .ToLookup(source => BasisPage.AddressOf(source.Url!));

        void Add(PageRow row)
        {
            if (held.Add(row.Address))
                rows.Add(row);
        }

        PageRow Found(string url, string site, FetchedPage? looked, PageRowState otherwise)
        {
            var page = basis?.Page(url);
            var source = cited[BasisPage.AddressOf(url)].FirstOrDefault();
            var state =
                source is { IsRemoved: true } && page is null ? PageRowState.Rejected
                : page?.Related is { Confirmed: false } ? PageRowState.Proposed
                : page?.Related is not null ? PageRowState.Related
                : otherwise;

            return new(url, site, state)
            {
                Looked = looked,
                Basis = page,
                Source = source,
            };
        }

        foreach (var lookup in lookups)
        {
            foreach (var page in lookup.Pages)
                Add(
                    Found(
                        page.Url,
                        page.Site,
                        page,
                        !CountedSites.Contains(lookup.Site) ? PageRowState.Shown
                            : page.Chosen is PageChoiceKind.Added ? PageRowState.Added
                            : page.Chosen is PageChoiceKind.Promoted ? PageRowState.Promoted
                            : PageRowState.Counted
                    )
                );

            foreach (var page in lookup.Candidates ?? [])
                Add(
                    Found(
                        page.Url,
                        page.Site,
                        page,
                        basis?.Page(page.Url) is { IsCounted: true }
                            ? PageRowState.Counted
                            : PageRowState.Candidate
                    )
                );

            foreach (var page in lookup.Rejected ?? [])
                Add(
                    new(page.Url, page.Site, PageRowState.Rejected)
                    {
                        Looked = page,
                        Source = cited[BasisPage.AddressOf(page.Url)].FirstOrDefault(),
                    }
                );
        }

        // The judge's own pages, in the order it cited them, so a row keeps its place when dropped.
        foreach (var source in sources.Where(source => source.Url is { Length: > 0 }))
        {
            if (basis?.Page(source.Url!) is { } page)
                Add(Found(page.Url, page.Site, null, Standing(page)));
            else if (
                source is
                { IsRemoved: true, Kind: SourceKind.Authoritative or SourceKind.Corroborating }
            )
                Add(new(source.Url!, SiteName(source), PageRowState.Rejected) { Source = source });
        }

        foreach (var page in basis?.Pages.Where(page => page.Url.Length > 0) ?? [])
            Add(Found(page.Url, page.Site, null, Standing(page)));

        return rows;
    }

    private static PageRowState Standing(BasisPage page) =>
        page.IsCounted ? PageRowState.Counted : PageRowState.Shown;

    private static string SiteName(EvidenceSource source) =>
        source.Url!.Contains("hooktheory.com", StringComparison.OrdinalIgnoreCase) ? "Hooktheory"
        : source.Url!.Contains("musicnotes.com", StringComparison.OrdinalIgnoreCase) ? "Musicnotes"
        : source.Host ?? source.Url!;
}
