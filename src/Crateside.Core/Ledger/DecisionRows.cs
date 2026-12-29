using System.Text.Json;
using System.Text.Json.Serialization;
using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Imports;
using Crateside.Core.Marks;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Plans;
using Crateside.Core.Playlist;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Ledger;

internal sealed class PageChoiceRow
{
    public long Id { get; set; }
    public string TrackKey { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public PageChoiceKind Kind { get; set; }

    /// <summary>The page as the person saw it, as JSON.</summary>
    public string Page { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
    public DateTimeOffset? UndoneAt { get; set; }

    public static PageChoiceRow From(string trackKey, PageChoice choice) =>
        new()
        {
            TrackKey = trackKey,
            Url = choice.Url,
            Kind = choice.Kind,
            Page = JsonSerializer.Serialize(choice.Page, DecisionJsonContext.Default.FetchedPage),
            At = choice.At,
            UndoneAt = choice.UndoneAt,
        };

    public PageChoice ToChoice() =>
        new()
        {
            Url = Url,
            Kind = Kind,
            Page = JsonSerializer.Deserialize(Page, DecisionJsonContext.Default.FetchedPage)!,
            At = At,
            UndoneAt = UndoneAt,
        };
}

internal sealed class SourceRemovalRow
{
    public long Id { get; set; }
    public string TrackKey { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public DateTimeOffset At { get; set; }
    public DateTimeOffset? UndoneAt { get; set; }

    public static SourceRemovalRow From(string trackKey, SourceRemoval removal) =>
        new()
        {
            TrackKey = trackKey,
            Source = removal.Source,
            At = removal.At,
            UndoneAt = removal.UndoneAt,
        };

    public SourceRemoval ToRemoval() => new(Source, At) { UndoneAt = UndoneAt };
}

internal sealed class TrackMarkRow
{
    public string Song { get; set; } = string.Empty;
    public TrackMark Mark { get; set; }
}

internal sealed class MeasuringExclusionRow
{
    public long Id { get; set; }
    public string Song { get; set; } = string.Empty;

    /// <summary>Null on the one row that marks the whole track.</summary>
    public double? StartSeconds { get; set; }
    public double? EndSeconds { get; set; }
    public string? Typed { get; set; }
    public string Reason { get; set; } = string.Empty;

    public static IEnumerable<MeasuringExclusionRow> From(MeasuringExclusion record) =>
        record.Reason is { } reason
            ? [new() { Song = record.Song, Reason = reason }]
            : record.Stretches.Select(stretch => new MeasuringExclusionRow
            {
                Song = record.Song,
                StartSeconds = stretch.StartSeconds,
                EndSeconds = stretch.EndSeconds,
                Typed = stretch.Typed,
                Reason = stretch.Reason,
            });

    public MeasuringStretch? ToStretch() =>
        this is { StartSeconds: { } start, EndSeconds: { } end }
            ? new MeasuringStretch
            {
                StartSeconds = start,
                EndSeconds = end,
                Typed = Typed ?? string.Empty,
                Reason = Reason,
            }
            : null;
}

internal sealed class GenreRow
{
    public string Song { get; set; } = string.Empty;

    /// <summary>Every label the sources gave, in the lookup's order, as a JSON list.</summary>
    public string Heard { get; set; } = "[]";

    public string? RecordingMbid { get; set; }
    public DateTimeOffset? LookedUpAt { get; set; }
    public string? Learned { get; set; }
    public string? LearnedFrom { get; set; }

    /// <summary>The person's own genres, as a JSON list.</summary>
    public string Mine { get; set; } = "[]";

    /// <summary>Every genre crateside has asked to be written onto the song's files, as a JSON list.</summary>
    public string Tagged { get; set; } = "[]";

    public string Rejected { get; set; } = "[]";
    public string RemovalsSeen { get; set; } = "[]";
    public string SeenWithout { get; set; } = "[]";

    /// <summary>Where each of the person's genres was given, as a JSON object by genre; a genre it does not name is unknown (#193).</summary>
    public string Origins { get; set; } = "{}";

    public static GenreRow From(GenreRecord record) =>
        new()
        {
            Song = record.Song,
            Heard = Json(record.Heard),
            RecordingMbid = record.RecordingMbid,
            LookedUpAt = record.LookedUpAt,
            Learned = record.Learned,
            LearnedFrom = record.LearnedFrom,
            Mine = Json(record.Mine),
            Tagged = Json(record.Tagged),
            Rejected = Json(record.Rejected),
            RemovalsSeen = Json(record.RemovalsSeen),
            SeenWithout = Json(record.SeenWithout),
            Origins = JsonSerializer.Serialize(
                record.Origins.ToDictionary(
                    pair => pair.Key,
                    pair => AnswerOrigins.Name(pair.Value)
                ),
                DecisionJsonContext.Default.DictionaryStringString
            ),
        };

    public GenreRecord ToRecord() =>
        new()
        {
            Song = Song,
            Heard = List(Heard),
            RecordingMbid = RecordingMbid,
            LookedUpAt = LookedUpAt,
            Learned = Learned,
            LearnedFrom = LearnedFrom,
            Mine = List(Mine),
            Tagged = List(Tagged),
            Rejected = List(Rejected),
            RemovalsSeen = List(RemovalsSeen),
            SeenWithout = List(SeenWithout),
            Origins = (
                JsonSerializer.Deserialize(
                    Origins,
                    DecisionJsonContext.Default.DictionaryStringString
                ) ?? []
            )
                .Where(pair => AnswerOrigins.Parse(pair.Value) is not null)
                .ToDictionary(pair => pair.Key, pair => AnswerOrigins.Parse(pair.Value)!.Value),
        };

    private static string Json(IReadOnlyList<string> values) =>
        JsonSerializer.Serialize([.. values], DecisionJsonContext.Default.ListString);

    private static List<string> List(string json) =>
        JsonSerializer.Deserialize(json, DecisionJsonContext.Default.ListString) ?? [];
}

internal sealed class FamiliarityRow
{
    public string Song { get; set; } = string.Empty;
    public int? Listeners { get; set; }
    public int? Pageviews { get; set; }
    public string? WikidataItem { get; set; }
    public DateTimeOffset? LookedUpAt { get; set; }
    public int LookupVersion { get; set; }
    public string? Settled { get; set; }

    /// <summary>Where the settled value was given; null for one kept before it was recorded (#193).</summary>
    public string? SettledOrigin { get; set; }

    /// <summary>Every value crateside has asked to be written onto the song's files, as a JSON list.</summary>
    public string Tagged { get; set; } = "[]";

    public string Rejected { get; set; } = "[]";
    public string RemovalsSeen { get; set; } = "[]";
    public string SeenWithout { get; set; } = "[]";

    public static FamiliarityRow From(FamiliarityRecord record) =>
        new()
        {
            Song = record.Song,
            Listeners = record.Listeners,
            Pageviews = record.Pageviews,
            WikidataItem = record.WikidataItem,
            LookedUpAt = record.LookedUpAt,
            LookupVersion = record.LookupVersion,
            Settled = record.Settled,
            SettledOrigin = record.SettledOrigin is { } origin ? AnswerOrigins.Name(origin) : null,
            Tagged = Json(record.Tagged),
            Rejected = Json(record.Rejected),
            RemovalsSeen = Json(record.RemovalsSeen),
            SeenWithout = Json(record.SeenWithout),
        };

    public FamiliarityRecord ToRecord() =>
        new()
        {
            Song = Song,
            Listeners = Listeners,
            Pageviews = Pageviews,
            WikidataItem = WikidataItem,
            LookedUpAt = LookedUpAt,
            LookupVersion = LookupVersion,
            Settled = Settled,
            SettledOrigin = AnswerOrigins.Parse(SettledOrigin),
            Tagged = List(Tagged),
            Rejected = List(Rejected),
            RemovalsSeen = List(RemovalsSeen),
            SeenWithout = List(SeenWithout),
        };

    private static string Json(IReadOnlyList<string> values) =>
        JsonSerializer.Serialize([.. values], DecisionJsonContext.Default.ListString);

    private static List<string> List(string json) =>
        JsonSerializer.Deserialize(json, DecisionJsonContext.Default.ListString) ?? [];
}

internal sealed class VocalAnswerRow
{
    public string Stem { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;

    /// <summary>Where the answer was given; null for one kept before it was recorded (#193).</summary>
    public string? Origin { get; set; }
}

internal sealed class LrclibAnswerRow
{
    public string TrackKey { get; set; } = string.Empty;
    public Lrclib.LrclibAnswer Answer { get; set; }
    public DateTimeOffset AskedAt { get; set; }
    public int Attempts { get; set; }
    public bool ChangedPlan { get; set; }
}

/// <summary>How many contributors a cited TheoryTab has, fetched once and kept beside the runs (ADR 0119).</summary>
internal sealed class PageContributorRow
{
    public string Url { get; set; } = string.Empty;
    public int? Contributors { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}

/// <summary>A run whose key crateside has seen on a filed or staged stem; never removed (ADR 0119).</summary>
internal sealed class TaggedRunRow
{
    public long RunId { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>The pages a later lookup found for a judged track, kept beside its runs; none of its runs is rewritten (ADR 0119).</summary>
internal sealed class RefreshedPageRow
{
    public string TrackKey { get; set; } = string.Empty;

    /// <summary><c>refresh</c> for a lookup made again, <c>working set</c> for one an earlier lookup left on disk.</summary>
    public string Origin { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    /// <summary>The sites' lookup, as JSON.</summary>
    public string Lookups { get; set; } = "[]";

    /// <summary>Cited pages the lookup did not find again, as JSON.</summary>
    public string Cited { get; set; } = "[]";
}

/// <summary>What a page stated when a check read it; only ever added (ADR 0132).</summary>
internal sealed class PageReadingRow
{
    public long Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public DateTimeOffset At { get; set; }

    /// <summary>The fetched page, as JSON.</summary>
    public string Page { get; set; } = string.Empty;
}

/// <summary>When a page was last checked, and the last edit date it had then (ADR 0132).</summary>
internal sealed class PageCheckRow
{
    public string Url { get; set; } = string.Empty;
    public DateTimeOffset CheckedAt { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
}

/// <summary>When the user last pressed Seen on a track's changed page (ADR 0132).</summary>
internal sealed class PageSeenRow
{
    public string TrackKey { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTimeOffset At { get; set; }
}

/// <summary>What the user said a page is about: a related recording, or with no relation the track's own (ADR 0132).</summary>
internal sealed class RelatedRecordingRow
{
    public long Id { get; set; }
    public string TrackKey { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public RecordingRelation? Relation { get; set; }
    public int Shift { get; set; }
    public DateTimeOffset At { get; set; }
    public DateTimeOffset? UndoneAt { get; set; }
}

internal sealed class TrackYearRow
{
    public string TrackKey { get; set; } = string.Empty;

    // Comma-separated.
    public string Years { get; set; } = string.Empty;
    public bool AtDownload { get; set; }
}

internal sealed class ReleaseFillRow
{
    public string TrackKey { get; set; } = string.Empty;
    public MusicBrainz.ReleaseFillOutcome Outcome { get; set; }
    public DateTimeOffset AskedAt { get; set; }
    public int Attempts { get; set; }
    public string? RecordingId { get; set; }
    public string? ReleaseId { get; set; }
    public int? Year { get; set; }

    // Not written since ADR 0118's label was dropped; kept so no migration is needed.
    public string? Label { get; set; }
    public string? ReleaseType { get; set; }
    public string? CoverFile { get; set; }
}

internal sealed class TrackInstructionRow
{
    public string TrackKey { get; set; } = string.Empty;

    /// <summary>The <see cref="StemPlan"/> as JSON; null when the person never chose.</summary>
    public string? Plan { get; set; }

    public string? Name { get; set; }
    public string? SourceUrl { get; set; }
    public bool AddedByUrl { get; set; }
    public string? DifferentFrom { get; set; }
    public string? AcceptedUpload { get; set; }
    public DateTimeOffset? CutRequestedAt { get; set; }
    public bool Backfill { get; set; }

    public static TrackInstructionRow From(TrackInstruction instruction) =>
        new()
        {
            TrackKey = instruction.TrackKey,
            Plan = instruction.Plan is { } plan
                ? JsonSerializer.Serialize(plan, DecisionJsonContext.Default.StemPlan)
                : null,
            Name = instruction.Name,
            SourceUrl = instruction.SourceUrl,
            AddedByUrl = instruction.AddedByUrl,
            DifferentFrom = instruction.DifferentFrom,
            AcceptedUpload = instruction.AcceptedUpload,
            CutRequestedAt = instruction.CutRequestedAt,
            Backfill = instruction.Backfill,
        };

    public TrackInstruction ToInstruction() =>
        new()
        {
            TrackKey = TrackKey,
            Plan = Plan is null
                ? null
                : JsonSerializer.Deserialize(Plan, DecisionJsonContext.Default.StemPlan),
            Name = Name,
            SourceUrl = SourceUrl,
            AddedByUrl = AddedByUrl,
            DifferentFrom = DifferentFrom,
            AcceptedUpload = AcceptedUpload,
            CutRequestedAt = CutRequestedAt,
            Backfill = Backfill,
        };
}

internal sealed class IntakeRow
{
    /// <summary>Arrival order, which is the order the records read back in.</summary>
    public long Id { get; set; }

    public string TrackKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? ChannelTitle { get; set; }
    public DateTimeOffset? AddedAt { get; set; }
    public PremiumOutlook PremiumOutlook { get; set; }
    public bool IsUnavailable { get; set; }
    public string? PageUrl { get; set; }
    public string? Artist { get; set; }
    public string? SongTitle { get; set; }

    /// <summary>The <see cref="Imports.Release"/> as JSON; null for a track from the playlist.</summary>
    public string? Release { get; set; }

    public DateTimeOffset? RemovalAttemptedAt { get; set; }
    public string? RemovalFailureReason { get; set; }
    public bool RemovalFailureCanSucceedLater { get; set; }
    public string? RemovedEntryId { get; set; }

    public static IntakeRow From(IntakeRecord record) =>
        new()
        {
            TrackKey = record.TrackKey,
            Title = record.Title,
            ChannelTitle = record.ChannelTitle,
            AddedAt = record.AddedAt,
            PremiumOutlook = record.PremiumOutlook,
            IsUnavailable = record.IsUnavailable,
            PageUrl = record.PageUrl,
            Artist = record.Artist,
            SongTitle = record.SongTitle,
            Release = record.Release is { } release
                ? JsonSerializer.Serialize(release, DecisionJsonContext.Default.Release)
                : null,
            RemovalAttemptedAt = record.RemovalAttemptedAt,
            RemovalFailureReason = record.RemovalFailure?.Reason,
            RemovalFailureCanSucceedLater = record.RemovalFailure is { CanSucceedLater: true },
            RemovedEntryId = record.RemovedEntryId,
        };

    public IntakeRecord ToRecord() =>
        new()
        {
            TrackKey = TrackKey,
            Title = Title,
            ChannelTitle = ChannelTitle,
            AddedAt = AddedAt,
            PremiumOutlook = PremiumOutlook,
            IsUnavailable = IsUnavailable,
            PageUrl = PageUrl,
            Artist = Artist,
            SongTitle = SongTitle,
            Release = Release is null
                ? null
                : JsonSerializer.Deserialize(Release, DecisionJsonContext.Default.Release),
            RemovalAttemptedAt = RemovalAttemptedAt,
            RemovalFailure = RemovalFailureReason is { } reason
                ? new RemovalFailure
                {
                    Reason = reason,
                    CanSucceedLater = RemovalFailureCanSucceedLater,
                }
                : null,
            RemovedEntryId = RemovedEntryId,
        };
}

/// <summary>The one row of playlist settings, <see cref="Only"/>.</summary>
internal sealed class PlaylistSettingsRow
{
    public const int Only = 1;

    public int Id { get; set; } = Only;
    public string? PlaylistId { get; set; }
    public int? RefreshMinutes { get; set; }
    public bool ConsumeOnArrival { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true
)]
[JsonSerializable(typeof(FetchedPage))]
[JsonSerializable(typeof(StemPlan))]
[JsonSerializable(typeof(Release))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class DecisionJsonContext : JsonSerializerContext { }
