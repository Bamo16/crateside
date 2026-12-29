namespace Crateside.Core.Tracks;

/// <summary>
/// How the one list is narrowed.
/// </summary>
public enum TrackFilter
{
    /// <summary>
    /// Work that is not finished — the default view, and the union of the four named views below.
    /// </summary>
    Unfinished,

    /// <summary>Staged and tagged: the warping view, and the one the user lives in.</summary>
    InStaging,

    /// <summary>A stem's warp is an auto warp, which the UI calls an auto warp.</summary>
    AutoWarp,

    /// <summary>Something automatic is happening, or is about to.</summary>
    InFlight,

    /// <summary>Stopped, parked, or carrying a finding.</summary>
    NeedsAttention,

    /// <summary>A counted page states another key than the verdict was recorded on (ADR 0132).</summary>
    PageChanged,

    /// <summary>Not warped yet, and beatdetect reads the tempo drifting: expect a hard warp (#75).</summary>
    TempoDrifts,

    /// <summary>A steady warp whose grid falls away from the audio, which a retype fixes (#96).</summary>
    OffItsTempo,

    /// <summary>A default clip whose start is not on a bar line of Live's ruler (#177).</summary>
    ClipOffBarLine,

    /// <summary>A verdict the judge made.</summary>
    JudgedVerdict,

    /// <summary>A verdict crateside's rules made, with no judge.</summary>
    RuledVerdict,

    /// <summary>A verdict the person gave on the song page.</summary>
    PersonsVerdict,

    /// <summary>No key yet: never judged, or the verdict was withheld.</summary>
    NoVerdict,

    /// <summary>A key the user chose without being sure (ADR 0127).</summary>
    NotSure,

    /// <summary>
    /// Every row there is, the finished library included. Answers "do I have this track in any
    /// shape or form", which is a search question.
    /// </summary>
    All,
}

/// <summary>The Tracks page's address: <c>/tracks?q=...&amp;filter=...</c>, so Back returns to the same list (#249).</summary>
public static class TracksQuery
{
    /// <summary>The query values for <c>GetUriWithQueryParameters</c>: a blank search drops <c>q</c>.</summary>
    public static Dictionary<string, object?> For(string search, TrackFilter filter) =>
        new()
        {
            ["q"] = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            ["filter"] = filter.ToString().ToLowerInvariant(),
        };
}

public static class TrackFilters
{
    /// <summary>Not a partition: a row can be in two views at once.</summary>
    public static bool Matches(this TrackRow row, TrackFilter filter) =>
        filter switch
        {
            TrackFilter.Unfinished => row.State is not TrackState.Done,
            TrackFilter.InStaging => row.State is TrackState.ReadyToWarp or TrackState.ReadyToMove,
            TrackFilter.AutoWarp => row.AutoWarp,
            TrackFilter.InFlight => row.State
                is TrackState.Queued
                    or TrackState.Downloading
                    or TrackState.Detecting
                    or TrackState.Judging
                    or TrackState.JudgedInLine
                    or TrackState.Separating
                    or TrackState.Staging
                    or TrackState.Tagging,
            TrackFilter.NeedsAttention => row.State
                is TrackState.Parked
                    or TrackState.GaveUp
                    or TrackState.Short
                || row.AuditNote is not null
                || row.Lookalike is not null
                || row.WaitingForPerson
                || row.NotSureEvidence is not null
                || row.AwaitingRename > 0,
            TrackFilter.PageChanged => row.PageChanged,
            TrackFilter.TempoDrifts => row.TempoDrifts,
            TrackFilter.OffItsTempo => row.OffItsTempo,
            TrackFilter.ClipOffBarLine => row.ClipStartsOffBarLine,
            TrackFilter.JudgedVerdict => row.KeyedBy is Ledger.DecidedBy.Judge,
            TrackFilter.RuledVerdict => row.KeyedBy is Ledger.DecidedBy.Rules,
            TrackFilter.PersonsVerdict => row.KeyedBy is Ledger.DecidedBy.Person,
            TrackFilter.NoVerdict => row.KeyedBy is null,
            TrackFilter.NotSure => row.NotSure,
            TrackFilter.All => true,
            _ => false,
        };

    /// <summary>
    /// The rows a view shows: a search looks through every track and ignores familiarity (#142),
    /// and Off its tempo puts the furthest off first.
    /// </summary>
    public static IEnumerable<TrackRow> Narrow(
        this IEnumerable<TrackRow> rows,
        TrackFilter filter,
        string? search = null,
        string? familiarity = null
    )
    {
        if (!string.IsNullOrWhiteSpace(search))
            return rows.Search(search).Rows;

        var shown = rows.Where(row => row.Matches(filter) && row.HasFamiliarity(familiarity));

        return filter is TrackFilter.OffItsTempo
            ? shown.OrderByDescending(row => Math.Abs(row.Bpm?.Off?.DriftMs ?? 0))
            : shown;
    }

    /// <summary>Whether this row's familiarity, as it is tagged, is <paramref name="value"/>; every row when none is asked for.</summary>
    public static bool HasFamiliarity(this TrackRow row, string? value) =>
        value is null || row.Familiarity?.Written == value;

    /// <summary>The filters the dashboard's verdict panel links to; the Tracks page shows a chip for one only while it is open.</summary>
    public static bool IsVerdictSource(this TrackFilter filter) =>
        filter
            is TrackFilter.JudgedVerdict
                or TrackFilter.RuledVerdict
                or TrackFilter.PersonsVerdict
                or TrackFilter.NoVerdict;

    /// <summary>How many rows are in each filter, over the whole list.</summary>
    public static int Count(this IEnumerable<TrackRow> rows, TrackFilter filter) =>
        rows.Count(row => row.Matches(filter));
}

/// <summary>How a state chip is drawn. Four colors, each meaning one thing.</summary>
public enum TrackChipStyle
{
    /// <summary>Nothing has happened yet.</summary>
    NeutralOutline,

    /// <summary>The machine is working on it right now.</summary>
    TealFilled,

    /// <summary>The machine will work on it, but is not yet.</summary>
    TealOutline,

    /// <summary>The user's turn.</summary>
    AmberFilled,

    /// <summary>Stopped, and nothing automatic will move it.</summary>
    RedOutline,

    /// <summary>Stopped after trying.</summary>
    RedFilled,

    /// <summary>Finished.</summary>
    GreenOutline,

    /// <summary>Set aside — dashed, because it is a deliberate absence rather than a state.</summary>
    DashedOutline,
}
