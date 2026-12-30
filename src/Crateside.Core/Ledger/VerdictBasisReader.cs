using System.Text.Json;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Ledger;

/// <summary>Reads each run's stored parts into a <see cref="VerdictBasis"/> (ADR 0119).</summary>
internal static class VerdictBasisReader
{
    /// <summary>Runs recorded before this moment come from the judge's own confidence, and its HIGH or MEDIUM tagged them (ADR 0119).</summary>
    public static readonly DateTimeOffset SwitchOver = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);

    private const string ObservedKey = "Original Published Key";

    /// <summary>The basis of every run in <paramref name="runs"/> (by run id), with those kept tagged marked.</summary>
    public static Dictionary<long, VerdictBasis> Read(
        LedgerContext context,
        IReadOnlyDictionary<long, LedgerRun> runs,
        bool earCounts
    )
    {
        var contributors = context
            .PageContributors.AsNoTracking()
            .Where(row => row.Contributors != null)
            .ToDictionary(row => Normal(row.Url), row => row.Contributors!.Value);
        var refreshed = Refreshed(context);
        var tagged = context.TaggedRuns.AsNoTracking().Select(row => row.RunId).ToHashSet();
        var choices = context
            .PageChoices.AsNoTracking()
            .Where(choice => choice.UndoneAt == null)
            .AsEnumerable()
            .ToLookup(choice => choice.TrackKey);
        var removals = context
            .SourceRemovals.AsNoTracking()
            .Where(removal => removal.UndoneAt == null)
            .AsEnumerable()
            .ToLookup(removal => removal.TrackKey, removal => Normal(removal.Source));
        var seen = context
            .PagesSeen.AsNoTracking()
            .AsEnumerable()
            .ToDictionary(row => (row.TrackKey, Normal(row.Url)), row => row.At);
        var rows = context
            .Runs.AsNoTracking()
            .Select(run => new
            {
                run.Id,
                run.Evidence,
                run.Lookups,
                run.SourceUrl,
                Sources = run.Sources.Select(source => new
                {
                    source.Url,
                    source.Kind,
                    source.States,
                    source.StatesKey,
                    source.StatesMode,
                    source.Relation,
                    source.Shift,
                    source.Note,
                }),
            })
            .AsEnumerable()
            .Where(run => runs.ContainsKey(run.Id))
            .ToList();
        var looked = rows.ToDictionary(run => run.Id, run => ReadLookups(run.Lookups));
        var timeline = PageTimeline.Read(
            context,
            rows.Select(run => (runs[run.Id].Timestamp, looked[run.Id]))
        );
        var confirmed = context
            .RelatedRecordings.AsNoTracking()
            .Where(row => row.UndoneAt == null)
            .AsEnumerable()
            .ToDictionary(row => (row.TrackKey, Normal(row.Url)));

        // The newest judge run citing a page says whether it is about a related recording.
        var proposed = new Dictionary<(string?, string), PageRelation>();

        foreach (var run in rows.OrderBy(run => runs[run.Id].Timestamp))
        {
            var held = runs[run.Id];

            if (held.DecidedBy is not DecidedBy.Judge)
                continue;

            var found = looked[run.Id]
                .SelectMany(Found)
                .Select(page => Normal(page.Url))
                .ToHashSet();

            foreach (var source in run.Sources.Where(source => source.Url is { Length: > 0 }))
            {
                var url = Normal(source.Url!);
                var relation =
                    source.Relation
                    ?? (
                        held.Timestamp < RelatedPages.FieldsSince && !found.Contains(url)
                            ? RelatedPages.SaidBy(
                                url,
                                held.Artist,
                                $"{source.States} {source.Note}"
                            )
                            : null
                    );
                var key = (TrackKeyOf(run.SourceUrl), url);

                if (relation is { } said)
                    proposed[key] = new(said, source.Shift ?? 0, false);
                else
                    proposed.Remove(key);
            }
        }

        var result = new Dictionary<long, VerdictBasis>();

        foreach (var run in rows)
        {
            var held = runs[run.Id];

            var trackKey = TrackKeyOf(run.SourceUrl);
            var pages = new Dictionary<string, BasisPageInput>();
            var found = looked[run.Id].SelectMany(Found).ToList();

            foreach (
                var source in run.Sources.Where(source =>
                    source
                        is {
                            Url: { Length: > 0 },
                            Kind: SourceKind.Authoritative or SourceKind.Corroborating
                        }
                )
            )
            {
                var lookup = found.FirstOrDefault(page => Normal(page.Url) == Normal(source.Url!));

                Merge(
                    pages,
                    new BasisPageInput(
                        source.Url!,
                        SiteOf(source.Url!, lookup?.Site),
                        source.Kind,
                        [source.StatesKey ?? source.States ?? string.Empty, .. KeysOf(lookup)],
                        ContributorsOf(lookup),
                        false
                    )
                );
            }

            foreach (var page in found)
                Merge(pages, From(page));

            if (trackKey is not null)
            {
                foreach (
                    var choice in choices[trackKey]
                        .Where(choice => choice.Kind is not PageChoiceKind.Rejected)
                )
                {
                    if (
                        JsonSerializer.Deserialize(
                            choice.Page,
                            DecisionJsonContext.Default.FetchedPage
                        ) is
                        { } chosen
                    )
                        Merge(pages, From(chosen));
                }

                foreach (var (at, page) in refreshed.GetValueOrDefault(trackKey) ?? [])
                    Merge(pages, From(page) with { Late = at > held.Timestamp });
            }

            var rejected = trackKey is null
                ? []
                : choices[trackKey]
                    .Where(choice => choice.Kind is PageChoiceKind.Rejected)
                    .Select(choice => Normal(choice.Url))
                    .Concat(removals[trackKey])
                    .ToHashSet();

            var inputs = pages
                .Where(page => !rejected.Contains(page.Key))
                .Select(page => Newest(page.Value, timeline, found))
                .Select(page =>
                    trackKey is not null
                    && confirmed.TryGetValue((trackKey, Normal(page.Url)), out var said)
                        ? page with
                        {
                            Related = said.Relation is { } relation
                                ? new(relation, said.Shift, true)
                                : null,
                            OwnRecording = said.Relation is null,
                        }
                        : page with
                        {
                            Related = proposed.GetValueOrDefault((trackKey, Normal(page.Url))),
                        }
                )
                .Select(page =>
                    page with
                    {
                        Contributors =
                            page.Site is "Hooktheory"
                            && contributors.TryGetValue(Normal(page.Url), out var stored)
                                ? Math.Max(stored, page.Contributors ?? 0)
                                : page.Contributors,
                    }
                )
                .ToList();

            var ear = run.Sources.FirstOrDefault(source => source.Kind is SourceKind.Ear);

            if (!held.NotSure && earCounts && ear is { StatesKey: { Length: > 0 } stated })
                inputs.Add(new(string.Empty, EarSite, null, [stated], null, false));

            var input = new BasisInput(
                held.Center is { } center ? MusicKey.Of(center) : null,
                held.RecordedConfidence is KeyConfidence.Withheld,
                held.DecidedBy,
                Readings(run.Evidence),
                inputs,
                held.Sections.Any(section => section.IsConfirmed),
                ear?.StatesKey ?? ear?.States,
                held.NotSure,
                held.NotSure && run.Evidence is { Length: > 0 } json && LateReading.IsStamped(json)
            );
            var basis = VerdictBasis.Derive(input);

            var taggedBefore =
                tagged.Contains(run.Id)
                || held.Timestamp < SwitchOver
                    && held.RecordedConfidence is KeyConfidence.High or KeyConfidence.Medium;

            if (
                taggedBefore
                && basis.Confidence is KeyConfidence.Low
                && held.DecidedBy is not DecidedBy.Person
            )
                basis = basis.KeptAsNotSure(held.RecordedConfidence);

            result[run.Id] = basis.WithPages([
                .. basis.Pages.Select(page =>
                {
                    var url = Normal(page.Url);

                    if (timeline.Of(url) is not { Count: > 0 } history)
                        return page;

                    page = page with
                    {
                        Heading = history
                            .Select(reading => reading.Page.Heading)
                            .LastOrDefault(heading => heading is { Length: > 0 }),
                        Written = AsWritten(page, history[^1].Page),
                    };

                    var since = held.Timestamp;

                    if (
                        trackKey is not null
                        && seen.TryGetValue((trackKey, url), out var at)
                        && at > since
                    )
                        since = at;

                    if (
                        trackKey is not null
                        && confirmed.TryGetValue((trackKey, url), out var related)
                        && related.At > since
                    )
                        since = related.At;

                    var source = run.Sources.FirstOrDefault(source =>
                        source.Url is { } cited && Normal(cited) == url
                    );
                    var statement = Statement(
                        source?.StatesKey ?? source?.States,
                        source?.StatesMode
                    );
                    var baseline = timeline.At(url, since);

                    if (baseline is null && statement is null)
                        baseline = history[0];

                    return page with
                    {
                        History = [.. history.Select(ReadingSummary.Of)],
                        Change = page.IsCounted
                            ? PageChange.Between(history[^1], baseline, statement, since)
                            : null,
                    };
                }),
            ]);
        }

        return result;
    }

    public const string EarSite = "Your ear";

    private static string? AsWritten(BasisPage page, FetchedPage newest) =>
        page.Related is { Confirmed: true } || RecordTimeCheck.KeyOf(page.StatedKey) is not { } key
            ? null
            : newest
                .Keys.Select(stated => stated.Key)
                .FirstOrDefault(text => RecordTimeCheck.KeyOf(PageChange.Plain(text)) == key);

    private static string? TrackKeyOf(string? sourceUrl) =>
        TrackKeys.TryParse(sourceUrl, out var parsed) ? parsed : null;

    /// <summary>The page with the keys its newest reading states; a page never read keeps what was said of it (ADR 0132).</summary>
    private static BasisPageInput Newest(
        BasisPageInput page,
        PageTimeline timeline,
        IReadOnlyList<FetchedPage> found
    )
    {
        if (page.Url.Length is 0 || timeline.Of(page.Url) is not [.., var newest])
            return page;

        var read = found.FirstOrDefault(seen => Normal(seen.Url) == Normal(page.Url));

        // Unchanged since the run read it, so what the run made of it stands.
        if (read is not null && Written(read).SequenceEqual(Written(newest.Page)))
            return page;

        // A harmonic minor or phrygian dominant reads as its collapsed key, as a run's statement does.
        List<string> keys = [.. KeysOf(newest.Page).Select(PageChange.Plain)];

        // "Scoring" and the like state nothing: what was said of the page stands.
        if (!keys.Any(Reads))
            return page;

        var tab = ContributorsOf(newest.Page);

        return page with
        {
            Keys = keys,
            PublishedKey = newest.Page.Keys.Any(key => key.Section is ObservedKey),
            Contributors = tab is { } now
                ? Math.Max(now, page.Contributors ?? 0)
                : page.Contributors,
        };
    }

    private static IEnumerable<(string?, string)> Written(FetchedPage page) =>
        page.Keys.Select(key => (key.Section, key.Key));

    private static bool Reads(string key) => RecordTimeCheck.KeyOf(key) is not null;

    private static string? Statement(string? key, DiatonicMode? mode) =>
        mode is { } named && key?.Split(' ') is [var tonic, ..] ? $"{tonic} {named}" : key;

    private static IEnumerable<FetchedPage> Found(SiteLookup lookup) =>
        lookup.Status is LookupStatus.Found ? lookup.Pages : [];

    private static BasisPageInput From(FetchedPage page) =>
        new(
            page.Url,
            SiteOf(page.Url, page.Site),
            null,
            KeysOf(page),
            ContributorsOf(page),
            page.Keys.Any(key => key.Section is ObservedKey)
        );

    private static List<string> KeysOf(FetchedPage? page) =>
        [.. page?.Keys.Select(key => key.Key) ?? []];

    private static int? ContributorsOf(FetchedPage? page) =>
        page?.Tab is { } tab ? tab.Contributors.Count : null;

    /// <summary>Adds a page, or fills what the page held lacks: contributors and keys.</summary>
    private static void Merge(Dictionary<string, BasisPageInput> pages, BasisPageInput page)
    {
        var url = Normal(page.Url);

        if (!pages.TryGetValue(url, out var held))
        {
            pages[url] = page;

            return;
        }

        pages[url] = held with
        {
            Contributors =
                held.Contributors is { } had && page.Contributors is { } now
                    ? Math.Max(had, now)
                    : held.Contributors ?? page.Contributors,
            Keys = [.. held.Keys, .. page.Keys.Where(key => !held.Keys.Contains(key))],
            PublishedKey = held.PublishedKey || page.PublishedKey,
            Late = held.Late && page.Late,
        };
    }

    internal static string Normal(string url) =>
        url.Trim()
            .ToLowerInvariant()
            .TrimEnd('/')
            .Replace("http://", "https://", StringComparison.Ordinal);

    internal static string SiteOf(string url, string? given)
    {
        var normal = Normal(url);

        return normal.Contains("hooktheory.com", StringComparison.Ordinal) ? "Hooktheory"
            : normal.Contains("musicnotes.com", StringComparison.Ordinal) ? "Musicnotes"
            : normal.Contains("ultimate-guitar.com", StringComparison.Ordinal) ? "Ultimate Guitar"
            : given is { Length: > 0 } ? given
            : Uri.TryCreate(normal, UriKind.Absolute, out var uri)
                ? uri.Host.Replace("www.", "", StringComparison.Ordinal)
            : normal;
    }

    private static IReadOnlyList<BasisReadingInput> Readings(string? evidence)
    {
        var machine = Machine(evidence);
        var results = AlgorithmResult.FromDto(machine?.Algorithms);

        return
        [
            .. new[] { "ffmpeg keydetect", "madmom", "Essentia edma" }.Select(name =>
                results.FirstOrDefault(result => result.Name == name) is { } read
                    ? new BasisReadingInput(
                        read.Label,
                        RecordTimeCheck.KeyOf(read.Key),
                        read.Confidence,
                        read is { KeyAgreeProfiles: { } profiles, KeyAgreeThirds: { } thirds }
                            ? profiles == VerdictRules.AllProfiles
                                && thirds == VerdictRules.AllThirds
                            : null
                    )
                    : new BasisReadingInput(AlgorithmResult.LabelOf(name), null, null)
            ),
        ];
    }

    private static MachineDto? Machine(string? json)
    {
        try
        {
            return json is { Length: > 0 }
                ? JsonSerializer.Deserialize(json, RunEvidenceJsonContext.Default.MachineDto)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static IReadOnlyList<SiteLookup> ReadLookups(string? json)
    {
        try
        {
            return json is null
                ? []
                : JsonSerializer.Deserialize(
                    json,
                    SiteLookupJsonContext.Default.IReadOnlyListSiteLookup
                ) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static Dictionary<string, List<(DateTimeOffset At, FetchedPage Page)>> Refreshed(
        LedgerContext context
    )
    {
        var result = new Dictionary<string, List<(DateTimeOffset, FetchedPage)>>();

        foreach (var row in context.RefreshedPages.AsNoTracking().AsEnumerable())
        {
            var pages = ReadLookups(row.Lookups)
                .SelectMany(Found)
                .Concat(
                    JsonSerializer.Deserialize(
                        row.Cited,
                        SiteLookupJsonContext.Default.IReadOnlyListFetchedPage
                    ) ?? []
                )
                .Select(page => (row.Origin is "refresh" ? row.At : DateTimeOffset.MinValue, page))
                .ToList();

            if (!result.TryAdd(row.TrackKey, pages))
                result[row.TrackKey].AddRange(pages);
        }

        return result;
    }
}
