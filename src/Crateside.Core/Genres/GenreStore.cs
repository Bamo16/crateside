using System.Text.Json.Serialization;
using Crateside.Core.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Genres;

/// <summary>
/// Each song's genres as the sources said them, as the person chose them and as learned from the
/// artist, kept in the ledger by song identity, as it keeps the key (ADR 0088, 0082).
/// </summary>
public sealed class GenreStore(LedgerStore ledger)
{
    private readonly Lock _gate = new();

    private Dictionary<string, GenreRecord>? _cached;

    /// <summary>Every record, by song identity.</summary>
    public IReadOnlyDictionary<string, GenreRecord> Read()
    {
        lock (_gate)
            return new Dictionary<string, GenreRecord>(
                _cached ??= Load(),
                StringComparer.OrdinalIgnoreCase
            );
    }

    /// <summary>Records what the sources said, leaving the person's genres and a learned one alone.</summary>
    public void Hear(string song, GenreHearing hearing, DateTimeOffset at) =>
        Update(
            song,
            record =>
                record with
                {
                    Heard = hearing.Labels,
                    RecordingMbid = hearing.RecordingMbid ?? record.RecordingMbid,
                    LookedUpAt = at,
                }
        );

    /// <summary>Adds the person's genre beside the song's others; a name matching one of the 29 without case is that genre (#251).</summary>
    /// <param name="origin">Where the person gave it: the page, or Live.</param>
    public void Choose(string song, string genre, AnswerOrigin origin = AnswerOrigin.Page)
    {
        if (!GenreVocabulary.IsName(genre))
            throw new ArgumentException($"'{genre}' cannot be a genre.", nameof(genre));

        genre = GenreVocabulary.Canonical(genre);

        Update(song, record => Chosen(record, genre, origin));
    }

    /// <summary>
    /// Brings back a genre the person removed, leaving every other genre as it is; when that does
    /// not bring it back (the sources no longer give it) it is chosen (#193).
    /// </summary>
    public void Restore(string song, string genre) =>
        Update(
            song,
            record =>
            {
                var restored = record with
                {
                    Rejected = [.. record.Rejected.Where(rejected => rejected != genre)],
                };

                return restored.Genres.Contains(genre)
                    ? restored
                    : Chosen(restored, genre, AnswerOrigin.Page);
            }
        );

    /// <summary>
    /// The person removed the genre on the song page: it stops being the song's and is not assigned
    /// again until they bring it back. No removal id, because no file said it; the next write to
    /// Live takes it off the files (#193).
    /// </summary>
    public void Remove(string song, string genre) => Update(song, record => Removed(record, genre));

    /// <summary>The person's own genres on every song, each once, for offering as they type a name (#193).</summary>
    public IReadOnlyList<string> OwnNames()
    {
        lock (_gate)
            return
            [
                .. (_cached ??= Load())
                    .Values.SelectMany(record => record.Mine)
                    .Where(name => !GenreVocabulary.IsGenre(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.OrdinalIgnoreCase),
            ];
    }

    private static GenreRecord Chosen(GenreRecord record, string genre, AnswerOrigin origin)
    {
        var mine = (IReadOnlyList<string>)[.. record.Mine.Where(held => held != genre), genre];

        return record with
        {
            Mine = mine,
            Origins = OriginsAmong(record, mine, (genre, origin)),
            Rejected = [.. record.Rejected.Where(rejected => rejected != genre)],
        };
    }

    private static GenreRecord Removed(GenreRecord record, string genre)
    {
        var mine = (IReadOnlyList<string>)[.. record.Mine.Where(held => held != genre)];

        return record with
        {
            Mine = mine,
            Origins = OriginsAmong(record, mine, null),
            Rejected = [.. record.Rejected.Union([genre])],
        };
    }

    /// <summary>The origins of the genres still the person's, with the one just given.</summary>
    private static IReadOnlyDictionary<string, AnswerOrigin> OriginsAmong(
        GenreRecord record,
        IReadOnlyList<string> mine,
        (string Genre, AnswerOrigin Origin)? given
    )
    {
        var origins = record
            .Origins.Where(pair => mine.Contains(pair.Key) && pair.Key != given?.Genre)
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        if (given is { } now)
            origins[now.Genre] = now.Origin;

        return origins;
    }

    /// <summary>
    /// The person took the genre off a file in Live: it stops being the song's, and is not assigned
    /// again until they choose it (ADR 0087).
    /// </summary>
    /// <param name="removal">Names the file's removal, which is not acted on twice.</param>
    public void Reject(string song, string genre, string removal) =>
        Update(
            song,
            record =>
                Removed(record, genre) with
                {
                    RemovalsSeen = [.. record.RemovalsSeen.Union([removal])],
                }
        );

    /// <summary>
    /// Gives a song the person has not answered what their answers say about its artist; a song
    /// they answered themselves is left alone (#61).
    /// </summary>
    public void Learn(string song, string genre, string artist)
    {
        if (!GenreVocabulary.IsGenre(genre))
            throw new ArgumentException(
                $"'{genre}' is not one of Ableton's genres.",
                nameof(genre)
            );

        Update(
            song,
            record =>
                record.IsTheUsersAnswer
                    ? record
                    : record with
                    {
                        Learned = genre,
                        LearnedFrom = artist,
                    }
        );
    }

    /// <summary>Takes back a genre learned from the artist, once the person's answers stop supporting it.</summary>
    public void Unlearn(string song) =>
        Update(
            song,
            record =>
                record.Learned is null && record.LearnedFrom is null
                    ? record
                    : record with
                    {
                        Learned = null,
                        LearnedFrom = null,
                    }
        );

    /// <summary>Notes the genres asked of each song's files, so a later change can take them off again.</summary>
    public void MarkTagged(IEnumerable<(string Song, IReadOnlyList<string> Genres)> asked)
    {
        lock (_gate)
        {
            var records = _cached ??= Load();
            var changed = asked
                .Select(song => (Record: records.GetValueOrDefault(song.Song), song.Genres))
                .Where(song =>
                    song.Record is not null && song.Genres.Except(song.Record.Tagged).Any()
                )
                .Select(song =>
                    song.Record! with
                    {
                        Tagged = [.. song.Record.Tagged, .. song.Genres.Except(song.Record.Tagged)],
                    }
                )
                .ToArray();

            if (changed.Length is 0)
                return;

            foreach (var record in changed)
                records[record.Song] = record;

            ledger.Save(context =>
            {
                foreach (var record in changed)
                    context.Upsert(
                        context.Genres,
                        row => row.Song == record.Song,
                        GenreRow.From(record)
                    );
            });
        }
    }

    /// <summary>
    /// Keeps which files were seen without a genre no longer wanted, so one that turns up there again is
    /// the person's (ADR 0131); an entry for a genre wanted again is dropped.
    /// </summary>
    public void SeeWithout(ILookup<string, string> seen)
    {
        lock (_gate)
        {
            var records = _cached ??= Load();
            var changed = records
                .Values.Select(record =>
                    (
                        Record: record,
                        Entries: SeenEntries.Kept(
                            record.SeenWithout,
                            seen[record.Song],
                            record.Retired.Select(GenreVocabulary.Keyword)
                        )
                    )
                )
                .Where(song => !song.Entries.SequenceEqual(song.Record.SeenWithout))
                .Select(song => song.Record with { SeenWithout = song.Entries })
                .ToArray();

            if (changed.Length is 0)
                return;

            foreach (var record in changed)
                records[record.Song] = record;

            ledger.Save(context =>
            {
                foreach (var record in changed)
                    context.Upsert(
                        context.Genres,
                        row => row.Song == record.Song,
                        GenreRow.From(record)
                    );
            });
        }
    }

    /// <summary>The records as <see cref="FollowSongs"/> would leave them, without saving.</summary>
    public IReadOnlyDictionary<string, GenreRecord> ReadFollowed(Func<string, string?> songFor)
    {
        lock (_gate)
            return Followed(_cached ??= Load(), songFor, out _);
    }

    /// <summary>Moves each record kept under a video ID onto the song the ledger has since judged it as; returns how many moved.</summary>
    public int FollowSongs(Func<string, string?> songFor)
    {
        lock (_gate)
        {
            var before = _cached ??= Load();
            var records = Followed(before, songFor, out var moved);

            if (moved is 0)
                return 0;

            _cached = records;
            ledger.Save(context =>
            {
                foreach (var gone in before.Keys.Where(song => !records.ContainsKey(song)))
                    context.Genres.RemoveRange(context.Genres.Where(row => row.Song == gone));

                foreach (
                    var record in records.Values.Where(record =>
                        !before.TryGetValue(record.Song, out var old) || old != record
                    )
                )
                    context.Upsert(
                        context.Genres,
                        row => row.Song == record.Song,
                        GenreRow.From(record)
                    );
            });

            return moved;
        }
    }

    private static Dictionary<string, GenreRecord> Followed(
        Dictionary<string, GenreRecord> before,
        Func<string, string?> songFor,
        out int moved
    )
    {
        var records = new Dictionary<string, GenreRecord>(before, StringComparer.OrdinalIgnoreCase);
        moved = SongKeys.Follow(records, songFor, Merged);

        return records;
    }

    /// <summary>The person's genres are kept wherever they were given; the later lookup stands.</summary>
    private static GenreRecord Merged(string song, GenreRecord moved, GenreRecord? held)
    {
        if (held is null)
            return moved with { Song = song };

        var lookup = held.LookedUpAt is not null ? held : moved;
        var learned = held.Learned is not null ? held : moved;

        return held with
        {
            Heard = lookup.Heard,
            RecordingMbid = held.RecordingMbid ?? moved.RecordingMbid,
            LookedUpAt = lookup.LookedUpAt,
            Learned = learned.Learned,
            LearnedFrom = learned.LearnedFrom,
            Mine = [.. moved.Mine.Union(held.Mine)],
            Origins = moved
                .Origins.Concat(held.Origins)
                .GroupBy(pair => pair.Key)
                .ToDictionary(group => group.Key, group => group.Last().Value),
            Tagged = [.. held.Tagged.Union(moved.Tagged)],
            Rejected = [.. held.Rejected.Union(moved.Rejected)],
            RemovalsSeen = [.. held.RemovalsSeen.Union(moved.RemovalsSeen)],
            SeenWithout = [.. held.SeenWithout.Union(moved.SeenWithout)],
        };
    }

    private void Update(string song, Func<GenreRecord, GenreRecord> change)
    {
        lock (_gate)
        {
            var records = _cached ??= Load();
            var changed = change(
                records.GetValueOrDefault(song) ?? new GenreRecord { Song = song }
            );

            records[song] = changed;
            ledger.Save(context =>
                context.Upsert(
                    context.Genres,
                    row => row.Song == changed.Song,
                    GenreRow.From(changed)
                )
            );
        }
    }

    private Dictionary<string, GenreRecord> Load() =>
        ledger
            .Query(context => context.Genres.AsNoTracking().ToList())
            .ToDictionary(row => row.Song, row => row.ToRecord(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>One song's genres: what the sources said, what crateside took from it, and what the person chose.</summary>
public sealed record GenreRecord
{
    /// <summary>The ledger's song identity, or the upload's video ID for a song it never judged.</summary>
    public required string Song { get; init; }

    /// <summary>Every label the sources gave, verbatim, in the lookup's order: MusicBrainz recording, MusicBrainz artist, Deezer, iTunes.</summary>
    public IReadOnlyList<string> Heard { get; init; } = [];

    /// <summary>The MusicBrainz recording the lookup matched, or null when none matched.</summary>
    public string? RecordingMbid { get; init; }

    /// <summary>When the sources were last asked, or null when they never have been.</summary>
    public DateTimeOffset? LookedUpAt { get; init; }

    /// <summary>A genre taken from the person's answers for the artist, used only where the sources map onto nothing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Learned { get; init; }

    /// <summary>The artist whose answers the learned genre came from.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LearnedFrom { get; init; }

    /// <summary>The genres the person chose: among the 29, or of their own.</summary>
    public IReadOnlyList<string> Mine { get; init; } = [];

    /// <summary>Every genre crateside has asked to be written onto the song's files.</summary>
    public IReadOnlyList<string> Tagged { get; init; } = [];

    /// <summary>Genres the person took off in Live, which are not assigned again until they choose them.</summary>
    public IReadOnlyList<string> Rejected { get; init; } = [];

    /// <summary>Each removal already acted on, per stem file, so a choice made since is not undone by the same removal.</summary>
    public IReadOnlyList<string> RemovalsSeen { get; init; } = [];

    /// <summary>Each file and keyword seen without a genre crateside no longer wants.</summary>
    public IReadOnlyList<string> SeenWithout { get; init; } = [];

    /// <summary>Where each of the person's genres was given. A genre of theirs it does not name was kept before this was recorded (#193).</summary>
    public IReadOnlyDictionary<string, AnswerOrigin> Origins { get; init; } =
        new Dictionary<string, AnswerOrigin>();

    /// <summary>Where one genre of the song came from, for the page to say (#193).</summary>
    public GenreOrigin OriginOf(string genre) =>
        Rejected.Contains(genre) ? GenreOrigin.Removed
        : Mine.Contains(genre)
            ? Origins.TryGetValue(genre, out var origin) && origin is AnswerOrigin.Live
                    ? GenreOrigin.SetInLive
                : GenreOrigin.YourCall
        : Learned == genre && !FromSources.Contains(genre) ? GenreOrigin.Learned
        : GenreOrigin.LookedUp;

    /// <summary>Genres the person took off that the song does not have, in the order they were removed.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Removed => [.. Rejected.Except(Genres)];

    /// <summary>The sources' labels, kept as the song's styles and never written as tags.</summary>
    public IReadOnlyList<string> Styles => Heard;

    /// <summary>What the sources' labels map onto, at most two of the 29.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> FromSources => GenreMapping.Pick(Heard);

    /// <summary>What crateside assigns: the sources' genres, else the one learned from the artist.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Assigned =>
        FromSources is [_, ..] sources ? sources
        : Learned is { } learned ? [learned]
        : [];

    /// <summary>The person chose one of the 29, so the artist learner leaves the song alone.</summary>
    [JsonIgnore]
    public bool IsTheUsersAnswer => Mine.Any(GenreVocabulary.IsGenre);

    /// <summary>The person's newest pick of the 29, the one answer that teaches the artist learner (ADR 0033, #251).</summary>
    [JsonIgnore]
    public string? Teaches => Mine.LastOrDefault(GenreVocabulary.IsGenre);

    /// <summary>The genres to write: crateside's with the person's beside them; never one they took off.</summary>
    public IReadOnlyList<string> Genres =>
        [.. Assigned.Concat(Mine).Distinct().Where(genre => !Rejected.Contains(genre))];

    /// <summary>Genres crateside asked to be written before that the song no longer has.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Retired => [.. Tagged.Except(Genres)];
}

/// <summary>Where a song's genre came from, as the song page says it (#193).</summary>
public enum GenreOrigin
{
    LookedUp,
    Learned,
    YourCall,
    SetInLive,
    Removed,
}

/// <summary>What one lookup found: the labels of every source, and the recording MusicBrainz matched.</summary>
public sealed record GenreHearing(IReadOnlyList<string> Labels, string? RecordingMbid);
