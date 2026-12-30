using System.Text.Json.Serialization;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;

namespace Crateside.Core.Ledger;

/// <summary>keydetect-harness's ranking of a page; only gold and silver pages count (ADR 0119).</summary>
public enum PageTier
{
    Bronze,
    Silver,
    Gold,
}

public enum DetectorStance
{
    Unread,
    Agrees,
    Dissents,
}

/// <summary>What a page states of the verdict's key.</summary>
public enum PageStance
{
    Agrees,
    StatesAnother,
}

/// <summary>keydetect-harness's confidence, computed from a basis's pages alone.</summary>
public enum CorpusConfidence
{
    Low,
    Medium,
    High,
    Disputed,
}

/// <summary>One of keydetect, madmom and Essentia, by where it stands on the verdict's key.</summary>
public sealed record BasisReading(
    string Name,
    DetectorStance Stance,
    string? Key,
    double? Confidence,
    bool? AllCountsAgree = null
)
{
    public const double ConfidentMadmom = 0.80;

    /// <summary>
    /// Whether keydetect's reading is firm enough for one backer to settle a key (ADR 0076, amended 2026-12-16): all four key
    /// profiles and all three third-readings agree when the evidence holds the counts (keydetect 1.9.0 on), else
    /// <c>r</c> of 0.80 as before.
    /// </summary>
    public bool IsFirm => AllCountsAgree ?? (Confidence ?? 0) >= VerdictBasis.KeydetectFirm;

    /// <summary>madmom dissenting at 0.80 or more, the one dissent worth stopping for (ADR 0076).</summary>
    public bool IsConfidentDissent =>
        Name is "madmom" && Stance is DetectorStance.Dissents && Confidence >= ConfidentMadmom;
}

/// <summary>A human page that states a key, ranked, and whether it agrees with the verdict.</summary>
public sealed record BasisPage(
    string Site,
    string Url,
    PageTier Tier,
    PageStance Stance,
    string? StatedKey,
    int? Contributors
)
{
    public bool IsCounted => Tier is not PageTier.Bronze && Related is not { Confirmed: false };

    /// <summary>Set where the page describes a related recording: proposed by the judge, or confirmed by the user (ADR 0132).</summary>
    public PageRelation? Related { get; init; }

    /// <summary>The user said a page proposed as a related recording is the track's own (ADR 0132).</summary>
    public bool OwnRecording { get; init; }

    /// <summary>The page's title, from its newest reading that has one.</summary>
    [JsonIgnore]
    public string? Heading { get; init; }

    /// <summary><see cref="StatedKey"/> as the page itself spells it; null where no reading holds it.</summary>
    [JsonIgnore]
    public string? Written { get; init; }

    /// <summary>A page address as two of them are compared.</summary>
    public static string AddressOf(string url) => VerdictBasisReader.Normal(url);

    /// <summary>How the newest reading differs from the baseline; null when it does not (ADR 0132).</summary>
    public PageChange? Change { get; init; }

    /// <summary>Every reading held of the page, oldest first; the last is the one counted (ADR 0132).</summary>
    public IReadOnlyList<ReadingSummary> History { get; init; } = [];

    public string Why =>
        Related is { Confirmed: false } ? $"{Site}: proposed by the judge as a related recording"
        : Site is "Hooktheory"
            ? $"Hooktheory, {(Contributors is { } n ? $"{n} contributor{(n is 1 ? "" : "s")}" : "contributors unknown")}: {Tier.ToString().ToLowerInvariant()}"
        : $"{Site}: {Tier.ToString().ToLowerInvariant()}";
}

/// <summary>What a verdict rests on, and the confidence calculated from it (ADR 0119). Derived when the verdict is read, never stored.</summary>
public sealed record VerdictBasis
{
    /// <summary>The row of the calculation that matched; 0 for a withheld verdict.</summary>
    public required int Row { get; init; }

    public required KeyConfidence Confidence { get; init; }

    public IReadOnlyList<BasisReading> Readings { get; init; } = [];

    public IReadOnlyList<BasisPage> Pages { get; init; } = [];

    /// <summary>The person set the key.</summary>
    public bool YourCall { get; init; }

    /// <summary>The person set the key without being sure, so the rest of the basis grades it (ADR 0127).</summary>
    public bool NotSure { get; init; }

    /// <summary>Whether <paramref name="url"/> is one of the verdict's pages.</summary>
    public bool HasPage(string url) => Page(url) is not null;

    /// <summary>The verdict's page at <paramref name="url"/>, or null.</summary>
    public BasisPage? Page(string url)
    {
        var page = VerdictBasisReader.Normal(url);

        return Pages.FirstOrDefault(held => VerdictBasisReader.Normal(held.Url) == page);
    }

    /// <summary>For a call that is not sure: what later evidence names another key, or null (ADR 0127).</summary>
    public string? NewEvidenceAgainst { get; init; }

    /// <summary>What the person said they hear, where it was sent with bars and counts for nothing here.</summary>
    public string? YourEar { get; init; }

    /// <summary>The judge decided on a key the evidence stands against: fewer than two detectors name it, madmom dissents confidently, or a counted page states another.</summary>
    public bool OverDissent { get; init; }

    /// <summary>The judge placed a second key centre that something independent of it confirmed.</summary>
    public bool PlacedSecondCentre { get; init; }

    public CorpusConfidence? Corpus { get; init; }

    /// <summary>The calculation puts an already tagged verdict below the tag line: it keeps the grade it was tagged under and reads as not sure (ADR 0119).</summary>
    public bool KeptTagged { get; init; }

    public IEnumerable<BasisPage> CountedPages => Pages.Where(page => page.IsCounted);

    /// <summary>A counted page states another key or number than the verdict was recorded on (ADR 0132).</summary>
    public bool PageChanged => CountedPages.Any(page => page.Change is not null);

    public int DetectorsAgreeing =>
        Readings.Count(reading => reading.Stance is DetectorStance.Agrees);

    /// <summary>The song page's one-line basis.</summary>
    public string Line { get; init; } = string.Empty;

    /// <summary>The verdict reads as not sure wherever it is shown, and its stems go in Key caveat (ADR 0127).</summary>
    [JsonIgnore]
    public bool ReadsNotSure =>
        Confidence is not KeyConfidence.Withheld && (NotSure || (KeptTagged && !YourCall));

    /// <summary>The Tracks page's word for the basis; null when the verdict is withheld.</summary>
    public string? Word =>
        Confidence is KeyConfidence.Withheld ? null
        : NotSure ? "your call, not sure"
        : YourCall ? "your call"
        : ReadsNotSure ? $"{Grounds}, not sure"
        : Grounds;

    private string Grounds =>
        OverDissent ? "mixed evidence"
        : CountedPages.Any(page => page.Stance is PageStance.Agrees) ? "page-backed"
        : "detectors only";

    /// <summary>The basis with what is known of each page's history, and its line saying so where one changed.</summary>
    internal VerdictBasis WithPages(IReadOnlyList<BasisPage> pages)
    {
        var basis = this with { Pages = pages };
        var changed = basis
            .CountedPages.Where(page => page.Change is not null)
            .Select(page => page.Site)
            .Distinct()
            .ToList();

        return changed.Count is 0
            ? basis
            : basis with
            {
                Line = $"{Line}, {string.Join(" + ", changed)} changed since the verdict",
            };
    }

    /// <param name="recorded">The decider's own grade; where it gave none that tags, the verdict was tagged as MEDIUM.</param>
    internal VerdictBasis KeptAsNotSure(KeyConfidence recorded) =>
        this with
        {
            Confidence = recorded is KeyConfidence.High ? KeyConfidence.High : KeyConfidence.Medium,
            KeptTagged = true,
            Line = $"not sure, {Line}",
        };

    /// <summary>The confidence the rows give, from a verdict's stored parts.</summary>
    internal static VerdictBasis Derive(BasisInput input)
    {
        var key = input.Key;
        var readings = input
            .Readings.Select(reading =>
                reading.Key is null
                    ? new BasisReading(reading.Name, DetectorStance.Unread, null, null)
                    : new BasisReading(
                        reading.Name,
                        reading.Key == key ? DetectorStance.Agrees : DetectorStance.Dissents,
                        reading.Key.LedgerName,
                        reading.Confidence,
                        reading.AllCountsAgree
                    )
            )
            .ToList();
        var pages = key is null ? new List<BasisPage>() : PagesOf(input.Pages, key);
        var (row, confidence) = Calculate(input, readings, pages);
        var counted = pages.Where(page => page.IsCounted).ToList();
        var over =
            input.By is DecidedBy.Judge
            && confidence is not KeyConfidence.Withheld
            && (
                readings.Count(reading => reading.Stance is DetectorStance.Agrees) < 2
                || readings.Any(reading => reading.IsConfidentDissent)
                || counted.Any(page => page.Stance is PageStance.StatesAnother)
            );
        var basis = new VerdictBasis
        {
            Row = row,
            Confidence = confidence,
            Readings = readings,
            Pages = pages,
            YourCall = input.By is DecidedBy.Person && confidence is not KeyConfidence.Withheld,
            YourEar = input.NotSure ? null : input.EarKey,
            NotSure =
                input.By is DecidedBy.Person
                && input.NotSure
                && confidence is not KeyConfidence.Withheld,
            NewEvidenceAgainst =
                input.By is DecidedBy.Person && input.NotSure
                    ? NewEvidenceOf(input, readings, counted)
                    : null,
            OverDissent = over,
            PlacedSecondCentre =
                input.By is DecidedBy.Judge
                && confidence is not KeyConfidence.Withheld
                && input.PlacedSecond,
            Corpus = CorpusOf(pages),
        };

        return basis with
        {
            Line = LineOf(basis),
        };
    }

    /// <summary>What found after the call names another key: a counted page a later lookup found, or two or more detectors, once read again, naming one other key (ADR 0127).</summary>
    private static string? NewEvidenceOf(
        BasisInput input,
        List<BasisReading> readings,
        List<BasisPage> counted
    )
    {
        var late = input
            .Pages.Where(page => page.Late)
            .Select(page => VerdictBasisReader.Normal(page.Url))
            .ToHashSet();

        if (
            counted.FirstOrDefault(page =>
                page.Stance is PageStance.StatesAnother
                && late.Contains(VerdictBasisReader.Normal(page.Url))
            ) is
            { } found
        )
            return $"{found.Site} states {found.StatedKey}, found after your call";

        if (!input.ReadAfterVerdict)
            return null;

        return
            readings
                .Where(reading => reading is { Stance: DetectorStance.Dissents, Key: not null })
                .GroupBy(reading => reading.Key)
                .FirstOrDefault(group => group.Count() >= 2)
                is { } agreeing
            ? $"{string.Join(" and ", agreeing.Select(reading => reading.Name))} now read {agreeing.Key}"
            : null;
    }

    private static List<BasisPage> PagesOf(IReadOnlyList<BasisPageInput> raw, MusicKey key) =>
        [
            .. raw.Select(page =>
                    page
                        .Keys.Select(text =>
                            RecordTimeCheck.KeyOf(
                                page.Related is { Confirmed: true, Shift: var shift }
                                    ? RelatedPages.Moved(text, shift)
                                    : text
                            )
                        )
                        .OfType<MusicKey>()
                        .ToList()
                        is { Count: > 0 } stated
                        ? new BasisPage(
                            page.Site,
                            page.Url,
                            TierOf(page),
                            stated.Contains(key) ? PageStance.Agrees : PageStance.StatesAnother,
                            stated.Contains(key) ? null : stated[0].LedgerName,
                            page.Contributors
                        )
                        {
                            Related = page.Related,
                            OwnRecording = page.OwnRecording,
                        }
                        : null
                )
                .OfType<BasisPage>(),
        ];

    /// <summary>keydetect-harness's tiers from what crateside stores (ADR 0119).</summary>
    private static PageTier TierOf(BasisPageInput page) =>
        page.Site switch
        {
            "Hooktheory" => page.Contributors >= 3 ? PageTier.Gold : PageTier.Silver,
            "Musicnotes" => page.Kind is SourceKind.Authoritative
            || page is { Kind: null, PublishedKey: true }
                ? PageTier.Gold
                : PageTier.Bronze,
            "Ultimate Guitar" => PageTier.Bronze,
            VerdictBasisReader.EarSite => PageTier.Silver,
            _ => page.Kind is SourceKind.Authoritative ? PageTier.Silver : PageTier.Bronze,
        };

    private static (int Row, KeyConfidence Confidence) Calculate(
        BasisInput input,
        List<BasisReading> readings,
        List<BasisPage> pages
    )
    {
        if (input.Withheld || input.Key is null)
            return (0, KeyConfidence.Withheld);

        if (input.By is DecidedBy.Person && !input.NotSure)
            return (1, KeyConfidence.High);

        var counted = pages.Where(page => page.IsCounted).ToList();
        var agreeing = counted.Where(page => page.Stance is PageStance.Agrees).ToList();
        var dissenting = counted.Count - agreeing.Count;
        var detectors = readings.Count(reading => reading.Stance is DetectorStance.Agrees);
        var gold = agreeing.Count(page => page.Tier is PageTier.Gold);
        var goldAgainst = counted.Count(page =>
            page is { Stance: PageStance.StatesAnother, Tier: PageTier.Gold }
        );

        if (counted.Count > 0)
        {
            if (dissenting is 0)
            {
                return gold >= 2 ? (2, KeyConfidence.High)
                    : detectors >= 2 ? (3, KeyConfidence.High)
                    : detectors is 1 ? (4, KeyConfidence.Medium)
                    : gold >= 1 || agreeing.Count >= 2 ? (5, KeyConfidence.Medium)
                    : (6, KeyConfidence.Low);
            }

            return detectors >= 2 || gold > goldAgainst
                ? (7, KeyConfidence.Medium)
                : (8, KeyConfidence.Low);
        }

        BasisReading Of(string name) => readings.First(reading => reading.Name == name);

        var (keydetect, madmom, essentia) = (Of("keydetect"), Of("madmom"), Of("Essentia"));
        var agrees = (keydetect.Stance, madmom.Stance, essentia.Stance);

        if (agrees is (DetectorStance.Agrees, DetectorStance.Agrees, DetectorStance.Agrees))
            return (9, KeyConfidence.Medium);

        if (
            keydetect.Stance is DetectorStance.Agrees
            && (madmom.Stance is DetectorStance.Agrees || essentia.Stance is DetectorStance.Agrees)
        )
            return madmom.IsConfidentDissent || !keydetect.IsFirm
                ? (11, KeyConfidence.Low)
                : (10, KeyConfidence.Medium);

        return madmom.Stance is DetectorStance.Agrees && essentia.Stance is DetectorStance.Agrees
            ? (12, KeyConfidence.Low)
            : (13, KeyConfidence.Low);
    }

    /// <summary>keydetect's r from which it and one backer, with no page, tag the key, for evidence without the 1.9.0 counts (ADR 0119).</summary>
    public const double KeydetectFirm = 0.80;

    private static CorpusConfidence? CorpusOf(List<BasisPage> pages)
    {
        // The harness calls a single aural verification bronze.
        var rest = pages.Where(page => page.Site is not VerdictBasisReader.EarSite).ToList();
        var counted = rest.Where(page => page.IsCounted).ToList();

        if (counted.Any(page => page.Stance is PageStance.StatesAnother))
            return CorpusConfidence.Disputed;

        var gold = counted.Count(page => page.Tier is PageTier.Gold);
        var silver = counted.Count - gold;

        return gold >= 2 ? CorpusConfidence.High
            : gold is 1 || silver >= 2 ? CorpusConfidence.Medium
            : silver is 1 || pages.Any(page => page.Related is not { Confirmed: false })
                ? CorpusConfidence.Low
            : null;
    }

    private static string LineOf(VerdictBasis basis)
    {
        if (basis.Confidence is KeyConfidence.Withheld)
            return "no single key: " + ReadingsText(basis.Readings);

        var against = basis
            .Readings.Where(reading => reading.Stance is DetectorStance.Dissents)
            .ToList();

        if (basis.YourCall || basis.NotSure)
        {
            var backing = basis
                .CountedPages.Where(page => page.Stance is PageStance.Agrees)
                .Select(page => page.Site)
                .Distinct()
                .ToList();
            var call = basis.NotSure ? "your call, not sure" : "your call";

            if (backing.Count > 0)
                call += $", with {string.Join(" + ", backing)}";

            if (against.Count > 0)
                call +=
                    $"{(backing.Count > 0 ? ";" : ",")} against {Plural(against.Count, "detector")} ({string.Join(", ", against.Select(reading => reading.Key).Distinct())})";

            return call
                + string.Concat(
                    basis
                        .CountedPages.Where(page => page.Stance is PageStance.StatesAnother)
                        .Select(page => $"; {page.Site} states {page.StatedKey}")
                );
        }

        var counted = basis.CountedPages.Where(page => page.Stance is PageStance.Agrees).ToList();
        var parts = new List<string>();
        var agreeing = basis
            .Readings.Where(reading => reading.Stance is DetectorStance.Agrees)
            .ToList();
        var unread = basis
            .Readings.Where(reading => reading.Stance is DetectorStance.Unread)
            .ToList();

        parts.Add(
            string.Join(
                " + ",
                counted
                    .Select(page => page.Site)
                    .Distinct()
                    .Append(Agreeing(agreeing, basis.Readings.Count))
                    .Where(part => part.Length > 0)
            )
        );

        if (counted.Count is 0)
            parts[0] += ", no page";

        foreach (var dissent in against)
            parts.Add($"{dissent.Name} says {dissent.Key}{Round(dissent.Confidence)}");

        foreach (
            var page in basis.CountedPages.Where(page => page.Stance is PageStance.StatesAnother)
        )
            parts.Add($"{page.Site} states {page.StatedKey}");

        if (unread.Count > 0 && unread.Count < basis.Readings.Count)
            parts.Add($"{Names(unread)} never read it");

        var line = string.Join(", ", parts).TrimStart(',', ' ');

        return basis switch
        {
            { OverDissent: true } => $"{line}; {Over(basis)}",
            { PlacedSecondCentre: true } => $"{line}; judge, placed a second centre",
            _ => line,
        };
    }

    private static string Agreeing(List<BasisReading> agreeing, int total) =>
        agreeing.Count == total ? $"{total} detectors"
        : agreeing.Count is 0 ? "no detector"
        : agreeing.Count is 1 ? agreeing[0].Name + " alone"
        : string.Join(" + ", agreeing.Select(reading => reading.Name));

    private static string Over(VerdictBasis basis)
    {
        const string Chose = "the judge chose this key";
        var against = basis
            .Readings.Where(reading => reading.Stance is DetectorStance.Dissents)
            .ToList();
        var pages = basis
            .CountedPages.Where(page => page.Stance is PageStance.StatesAnother)
            .ToList();

        if (against.FirstOrDefault(reading => reading.IsConfidentDissent) is { } confident)
            return $"{Chose} over {Possessive(confident.Name)} {confident.Key}";

        if (pages.Count > 0)
            return $"{Chose} over {Listed(pages.Select(page => (page.Site, page.StatedKey)))}";

        return against.Count > 0
            ? $"{Chose} over {Listed(against.Select(reading => (reading.Name, reading.Key)))}"
            : $"{Chose} with too few detectors agreeing";
    }

    /// <summary><c>keydetect's and Essentia's C minor</c>, or each with its own key where they differ.</summary>
    private static string Listed(IEnumerable<(string Name, string? Key)> stated) =>
        string.Join(
            " and ",
            stated
                .GroupBy(one => one.Key)
                .Select(same =>
                    $"{string.Join(" and ", same.Select(one => Possessive(one.Name)))} {same.Key}"
                )
        );

    private static string Possessive(string name) => name.EndsWith('s') ? $"{name}'" : $"{name}'s";

    private static string ReadingsText(IEnumerable<BasisReading> readings) =>
        string.Join(
            ", ",
            readings
                .Where(reading => reading.Key is not null)
                .Select(reading => $"{reading.Name} {reading.Key}")
        );

    private static string Names(IReadOnlyList<BasisReading> readings) =>
        string.Join(" and ", readings.Select(reading => reading.Name));

    private static string Round(double? confidence) =>
        confidence is { } value ? $" ({value:0.00})" : string.Empty;

    private static string Plural(int count, string word) =>
        $"{count} {word}{(count is 1 ? string.Empty : "s")}";
}

/// <summary>A reading as the run stored it: a key as a detector spelled it, or none.</summary>
internal sealed record BasisReadingInput(
    string Name,
    MusicKey? Key,
    double? Confidence,
    bool? AllCountsAgree = null
);

/// <summary>A page as found in a run's sources, lookups and the person's choices, before it is ranked.</summary>
internal sealed record BasisPageInput(
    string Url,
    string Site,
    SourceKind? Kind,
    IReadOnlyList<string> Keys,
    int? Contributors,
    bool PublishedKey,
    bool Late = false
)
{
    public PageRelation? Related { get; init; }
    public bool OwnRecording { get; init; }
}

/// <summary>Everything the calculation reads of a verdict.</summary>
internal sealed record BasisInput(
    MusicKey? Key,
    bool Withheld,
    DecidedBy By,
    IReadOnlyList<BasisReadingInput> Readings,
    IReadOnlyList<BasisPageInput> Pages,
    bool PlacedSecond,
    string? EarKey,
    bool NotSure = false,
    bool ReadAfterVerdict = false
);
