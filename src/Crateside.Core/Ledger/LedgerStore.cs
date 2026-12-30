using System.Text.Json;
using System.Text.Json.Serialization;
using Crateside.Core.Audit;
using Crateside.Core.Orchestration.Verdict;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Ledger;

/// <summary>
/// crateside's ledger of key verdicts, in SQLite (docs/ledger.md): every read and write goes
/// through here (ADR 0055).
/// </summary>
public sealed class LedgerStore : IDisposable
{
    public const string InMemory = ":memory:";

    private const int BackupsKept = 7;

    private readonly Lock _gate = new();
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<LedgerContext> _options;
    private readonly string _databasePath;
    private readonly TimeProvider _time;
    private KeyLedger? _snapshot;

    private bool IsFile => _databasePath != InMemory;

    /// <summary>The JSONL export for reading by eye, rewritten after every change.</summary>
    public string? ExportPath => IsFile ? Path.ChangeExtension(_databasePath, ".jsonl") : null;

    /// <summary>Where the dated backups go: beside the database.</summary>
    public string? BackupFolder =>
        IsFile
            ? Path.Combine(
                Path.GetDirectoryName(Path.GetFullPath(_databasePath))!,
                "ledger-backups"
            )
            : null;

    public LedgerStore(CratesidePaths paths, TimeProvider time)
        : this(paths.LedgerDatabase, time) { }

    /// <param name="databasePath">The SQLite file, or <see cref="InMemory"/>, which keeps no backups or export.</param>
    public LedgerStore(string databasePath, TimeProvider time)
    {
        _databasePath = databasePath;
        _time = time;

        if (IsFile && Path.GetDirectoryName(Path.GetFullPath(databasePath)) is { } folder)
            Directory.CreateDirectory(folder);

        // One connection for the store's life: an in-memory database lives only as long as it.
        _connection = new SqliteConnection(ConnectionString(databasePath));
        _connection.Open();
        _options = new DbContextOptionsBuilder<LedgerContext>().UseSqlite(_connection).Options;

        using var context = Context();

        if (
            IsFile
            && context.Database.GetAppliedMigrations().Any()
            && context.Database.GetPendingMigrations().ToList() is [.., var newest]
        )
            BackUpBeforeMigrating(newest);

        context.Database.Migrate();
    }

    /// <summary>What crateside does with the ledger at each start: back it up, import, export.</summary>
    public void Start()
    {
        lock (_gate)
        {
            BackUp();
            Read();
            Export();
        }
    }

    /// <summary>Reads the person's decision tables under the store's lock.</summary>
    internal T Query<T>(Func<LedgerContext, T> read)
    {
        lock (_gate)
        {
            using var context = Context();

            return read(context);
        }
    }

    /// <summary>Changes the person's decision tables and saves them in one transaction.</summary>
    internal void Save(Action<LedgerContext> change)
    {
        lock (_gate)
        {
            using var context = Context();

            change(context);
            context.SaveChanges();
        }
    }

    /// <summary>Whether the Ear setting counts the person's ear as a silver page in a basis (ADR 0119); set from the settings.</summary>
    public bool EarCounts
    {
        get;
        set
        {
            lock (_gate)
            {
                if (field != value)
                    _snapshot = null;

                field = value;
            }
        }
    }

    /// <summary>
    /// Records each latest verdict whose key a stem carries and that clears the tag line, by the
    /// calculation or by its own recorded grade, so that it stays tagged (ADR 0119); returns how many were new.
    /// </summary>
    public int MarkTagged(IEnumerable<TaggedStem> stems)
    {
        lock (_gate)
        {
            var ledger = Read();
            var ids = new HashSet<long>();

            foreach (var stem in stems)
            {
                if (
                    stem.AppliedKey is { } applied
                    && ledger.TryGetLatestByTrackKey(stem.SourceTrackKey, out var run)
                    && applied.Equals(run.Key, StringComparison.OrdinalIgnoreCase)
                    && (
                        run.HasTaggableKey
                        || run.RecordedConfidence is KeyConfidence.High or KeyConfidence.Medium
                    )
                )
                    ids.Add(run.RunId);
            }

            if (ids.Count is 0)
                return 0;

            using var context = Context();

            ids.ExceptWith(context.TaggedRuns.Select(row => row.RunId));

            if (ids.Count is 0)
                return 0;

            context.TaggedRuns.AddRange(
                ids.Select(id => new TaggedRunRow { RunId = id, At = _time.GetUtcNow() })
            );
            context.SaveChanges();
            _snapshot = null;

            return ids.Count;
        }
    }

    /// <summary>Keeps that the user has seen how a page stands now, so only a later change is flagged (ADR 0132).</summary>
    public void MarkSeen(string trackKey, string url, DateTimeOffset at)
    {
        var page = VerdictBasisReader.Normal(url);

        Save(context =>
            context.Upsert(
                context.PagesSeen,
                row => row.TrackKey == trackKey && row.Url == page,
                new PageSeenRow
                {
                    TrackKey = trackKey,
                    Url = page,
                    At = at,
                }
            )
        );
        Invalidate();
    }

    /// <summary>The track's confirmed related recordings, by normalized page address (ADR 0132).</summary>
    internal Dictionary<string, (RecordingRelation Relation, int Shift)> RelatedFor(
        string trackKey
    ) =>
        Query(context =>
            context
                .RelatedRecordings.AsNoTracking()
                .Where(row =>
                    row.TrackKey == trackKey && row.UndoneAt == null && row.Relation != null
                )
                .ToDictionary(row => row.Url, row => (row.Relation!.Value, row.Shift))
        );

    /// <summary>Records what a page is about, a null relation being the track's own recording; replaces any before it.</summary>
    internal RelatedEdit Relate(
        string trackKey,
        string url,
        RecordingRelation? relation,
        int shift,
        DateTimeOffset at
    )
    {
        var page = VerdictBasisReader.Normal(url);
        List<RelatedRecordingRow> replaced = [];
        var added = new RelatedRecordingRow
        {
            TrackKey = trackKey,
            Url = page,
            Relation = relation,
            Shift = shift,
            At = at,
        };

        Save(context =>
        {
            replaced = Undo(context, trackKey, page, at);
            context.RelatedRecordings.Add(added);
        });
        Invalidate();

        return new(added.Id, [.. replaced.Select(row => row.Id)]);
    }

    /// <summary>Takes back what was said a page is about; false when nothing was in force.</summary>
    internal RelatedEdit? Unrelate(string trackKey, string url, DateTimeOffset at)
    {
        List<RelatedRecordingRow> taken = [];

        Save(context => taken = Undo(context, trackKey, VerdictBasisReader.Normal(url), at));
        Invalidate();

        return taken.Count > 0 ? new(null, [.. taken.Select(row => row.Id)]) : null;
    }

    /// <summary>Puts back what one edit of the related recordings changed, when what followed from it was refused.</summary>
    internal void Revert(RelatedEdit edit)
    {
        Save(context =>
        {
            context.RelatedRecordings.RemoveRange(
                context.RelatedRecordings.Where(row => row.Id == edit.Added)
            );

            foreach (
                var row in context.RelatedRecordings.Where(row => edit.Undone.Contains(row.Id))
            )
                row.UndoneAt = null;
        });
        Invalidate();
    }

    private static List<RelatedRecordingRow> Undo(
        LedgerContext context,
        string trackKey,
        string page,
        DateTimeOffset at
    )
    {
        var held = context
            .RelatedRecordings.Where(row =>
                row.TrackKey == trackKey && row.Url == page && row.UndoneAt == null
            )
            .ToList();

        foreach (var row in held)
            row.UndoneAt = at;

        return held;
    }

    /// <summary>Every checked page's last check, by normalized address.</summary>
    internal Dictionary<
        string,
        (DateTimeOffset CheckedAt, DateTimeOffset? EditedAt)
    > PageChecksByUrl() =>
        Query(context =>
            context
                .PageChecks.AsNoTracking()
                .ToDictionary(row => row.Url, row => (row.CheckedAt, row.EditedAt))
        );

    internal void SavePageCheck(string url, DateTimeOffset checkedAt, DateTimeOffset? editedAt) =>
        Save(context =>
            context.Upsert(
                context.PageChecks,
                row => row.Url == url,
                new PageCheckRow
                {
                    Url = url,
                    CheckedAt = checkedAt,
                    EditedAt = editedAt,
                }
            )
        );

    /// <summary>Adds a reading of a page and drops the read ledger, since every basis that counts it may change.</summary>
    internal void AddPageReading(string url, FetchedPage page, DateTimeOffset at)
    {
        Save(context =>
            context.PageReadings.Add(
                new PageReadingRow
                {
                    Url = url,
                    At = at,
                    Page = JsonSerializer.Serialize(
                        page,
                        SiteLookupJsonContext.Default.FetchedPage
                    ),
                }
            )
        );
        Invalidate();
    }

    /// <summary>The newest reading a check made of each page, by normalized address.</summary>
    internal Dictionary<string, FetchedPage> CheckedReadings() =>
        Query(context =>
        {
            var newest = new Dictionary<string, FetchedPage>();

            foreach (
                var row in context.PageReadings.AsNoTracking().AsEnumerable().OrderBy(r => r.At)
            )
            {
                if (
                    JsonSerializer.Deserialize(
                        row.Page,
                        SiteLookupJsonContext.Default.FetchedPage
                    ) is
                    { } page
                )
                    newest[row.Url] = page;
            }

            return newest;
        });

    /// <summary>Drops the read ledger so the next read derives every basis again, after a page choice or fetched page changes one.</summary>
    internal void Invalidate()
    {
        lock (_gate)
        {
            _snapshot = null;
        }
    }

    /// <summary>The ledger as it stands.</summary>
    public KeyLedger Read()
    {
        lock (_gate)
        {
            return _snapshot ??= Load();
        }
    }

    /// <summary>The evidence behind a song's latest verdict, or null when it has none.</summary>
    public RunEvidence? EvidenceFor(string song)
    {
        lock (_gate)
        {
            Read();

            using var context = Context();

            return
                context
                    .Runs.AsNoTracking()
                    .Where(run => run.Song == song)
                    .OrderByDescending(run => run.RecordedAt)
                    .FirstOrDefault()
                    is { } latest
                ? RunEvidence.From(latest.ToRecord())
                : null;
        }
    }

    /// <summary>A song's latest run as it was written, evidence and lookups included; null when it has none.</summary>
    public RunRecord? LatestRecord(string song)
    {
        lock (_gate)
        {
            using var context = Context();

            return context
                .Runs.AsNoTracking()
                .Where(run => run.Song == song)
                .OrderByDescending(run => run.RecordedAt)
                .FirstOrDefault()
                ?.ToRecord();
        }
    }

    /// <summary>The judge's run of a song: its latest run that is not a call of the user's, where the judge made it; else null.</summary>
    public RunEvidence? JudgeRunOf(string song)
    {
        lock (_gate)
        {
            using var context = Context();

            var latest = context
                .Runs.AsNoTracking()
                .Where(run => run.Song == song)
                .OrderByDescending(run => run.RecordedAt)
                .AsEnumerable()
                .Select(run => run.ToRecord())
                .FirstOrDefault(run => run.DecidedBy is not DecidedBy.Person);

            return latest is { DecidedBy: DecidedBy.Judge } ? RunEvidence.From(latest) : null;
        }
    }

    /// <summary>Resolves the video ID to its song first, so the song's latest run wins.</summary>
    public RunEvidence? EvidenceForTrackKey(string trackKey) =>
        Read().SongFor(trackKey) is { } song ? EvidenceFor(song) : null;

    /// <summary>The evidence behind every song's latest verdict, keyed by song identity.</summary>
    public IReadOnlyDictionary<string, RunEvidence> LatestEvidence()
    {
        lock (_gate)
        {
            Read();

            using var context = Context();

            return context
                .Runs.AsNoTracking()
                .AsEnumerable()
                .GroupBy(run => run.Song, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    song => song.Key,
                    song => RunEvidence.From(song.OrderBy(run => run.RecordedAt).Last().ToRecord()),
                    StringComparer.OrdinalIgnoreCase
                );
        }
    }

    /// <summary>
    /// The detectors' JSON behind every song's latest run that has any, keyed by song identity; a latest run with
    /// none is given as <c>{}</c> when <paramref name="withEmpty"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> LatestEvidenceJson(bool withEmpty = false)
    {
        lock (_gate)
        {
            using var context = Context();

            return context
                .Runs.AsNoTracking()
                .Select(run => new
                {
                    run.Song,
                    run.RecordedAt,
                    run.Evidence,
                })
                .AsEnumerable()
                .GroupBy(run => run.Song, StringComparer.OrdinalIgnoreCase)
                .Select(song => song.OrderBy(run => run.RecordedAt).Last())
                .Where(run => withEmpty || run.Evidence is not null)
                .ToDictionary(
                    run => run.Song,
                    run => run.Evidence ?? "{}",
                    StringComparer.OrdinalIgnoreCase
                );
        }
    }

    /// <summary>
    /// Rewrites the evidence of a song's latest run in place, without recording a run: the verdict, its
    /// time and its judging are untouched; a run with no evidence is edited from <c>{}</c>. False when the song has no
    /// such run or <paramref name="edit"/> returns null.
    /// </summary>
    public bool EditLatestEvidence(string song, Func<string, string?> edit)
    {
        lock (_gate)
        {
            using var context = Context();

            var latest = context
                .Runs.Where(run => run.Song == song)
                .OrderByDescending(run => run.RecordedAt)
                .FirstOrDefault();

            if (latest is null || edit(latest.Evidence ?? "{}") is not { } edited)
                return false;

            latest.Evidence = edited;
            context.SaveChanges();
            _snapshot = null;

            return true;
        }
    }

    /// <summary>
    /// Rewrites the evidence of every song's latest run that <paramref name="edit"/> returns a new text for, given
    /// the run's time; returns how many were rewritten. No run is recorded.
    /// </summary>
    public int EditEveryLatestEvidence(Func<DateTimeOffset, string, string?> edit)
    {
        lock (_gate)
        {
            using var context = Context();

            var edited = 0;

            foreach (
                var latest in context
                    .Runs.AsEnumerable()
                    .GroupBy(run => run.Song, StringComparer.OrdinalIgnoreCase)
                    .Select(song => song.OrderBy(run => run.RecordedAt).Last())
                    .Where(run => run.Evidence is not null)
            )
                if (edit(latest.RecordedAt, latest.Evidence!) is { } text)
                {
                    latest.Evidence = text;
                    edited++;
                }

            context.SaveChanges();

            if (edited > 0)
                _snapshot = null;

            return edited;
        }
    }

    /// <summary>Validates and stores a run, or says which field was refused and why.</summary>
    public RecordOutcome Record(RunRecord run)
    {
        lock (_gate)
        {
            using var context = Context();

            var outcome = Add(context, run);

            if (outcome is RecordOutcome.Recorded)
                Export();

            return outcome;
        }
    }

    /// <summary>
    /// Says an upload is the song another upload already is, carrying its verdict over; an upload
    /// the song already has is a skip.
    /// </summary>
    public RestateOutcome Restate(string fromTrackKey, string toUrl)
    {
        lock (_gate)
        {
            var ledger = Read();

            if (!YouTubeUrl.TryNormalize(toUrl, out var url))
                return new RestateOutcome.Refused($"{toUrl} is not an http(s) URL.");

            if (ledger.SongFor(fromTrackKey) is not { } song)
                return new RestateOutcome.Refused(
                    $"No run recorded for video ID {fromTrackKey}. A restatement adds an upload to a "
                        + "song the ledger already knows."
                );

            if (
                YouTubeUrl.TryGetVideoId(url, out var toTrackKey)
                && ledger.SongFor(toTrackKey) is { } held
                && held.Equals(song, StringComparison.OrdinalIgnoreCase)
            )
                return new RestateOutcome.AlreadyHeld(song);

            using var context = Context();

            if (LatestRunId(context, song) is not { } runId)
                return new RestateOutcome.Refused($"{song} has no run to restate.");

            context.Restatements.Add(
                new RestatementRow
                {
                    RecordedAt = _time.GetUtcNow(),
                    RunId = runId,
                    SourceUrl = url,
                }
            );
            context.SaveChanges();
            _snapshot = null;
            Export();

            return new RestateOutcome.Restated(song);
        }
    }

    /// <summary>A dated copy through SQLite's backup API, keeping the last seven.</summary>
    public void BackUp()
    {
        lock (_gate)
        {
            if (BackupFolder is not { } folder)
                return;

            Directory.CreateDirectory(folder);

            using (
                var backup = new SqliteConnection(
                    ConnectionString(
                        Path.Combine(folder, $"ledger-{_time.GetLocalNow():yyyyMMdd-HHmmss}.db")
                    )
                )
            )
            {
                backup.Open();
                _connection.BackupDatabase(backup);
            }

            foreach (
                var old in Directory
                    .EnumerateFiles(folder, "ledger-*.db")
                    .Order(StringComparer.Ordinal)
                    .SkipLast(BackupsKept)
            )
                File.Delete(old);
        }
    }

    private void BackUpBeforeMigrating(string migration)
    {
        var folder = BackupFolder!;

        Directory.CreateDirectory(folder);

        using var backup = new SqliteConnection(
            ConnectionString(Path.Combine(folder, $"before-{migration}.db"))
        );

        backup.Open();
        _connection.BackupDatabase(backup);
    }

    /// <summary>Every run and restatement as one JSON line each, oldest first.</summary>
    public void Export()
    {
        lock (_gate)
        {
            if (ExportPath is not { } path)
                return;

            using var context = Context();

            var runs = context.Runs.AsNoTracking().ToDictionary(run => run.Id);
            var lines = runs
                .Values.Select(run =>
                    (
                        run.RecordedAt,
                        Line: new ExportLine
                        {
                            Run = run.ToRecord() with { Evidence = null, Lookups = null },
                            Evidence = run.Evidence is { } json
                                ? JsonSerializer.Deserialize(
                                    json,
                                    LedgerStoreJsonContext.Default.JsonElement
                                )
                                : null,
                            Lookups = run.Lookups is { } found
                                ? JsonSerializer.Deserialize(
                                    found,
                                    LedgerStoreJsonContext.Default.JsonElement
                                )
                                : null,
                        }
                    )
                )
                .Concat(
                    context
                        .Restatements.AsNoTracking()
                        .AsEnumerable()
                        .Select(restatement =>
                            (
                                restatement.RecordedAt,
                                Line: new ExportLine
                                {
                                    Restatement = new ExportedRestatement
                                    {
                                        RecordedAt = restatement.RecordedAt,
                                        Song = runs[restatement.RunId].Song,
                                        SourceUrl = restatement.SourceUrl,
                                        Restates = runs[restatement.RunId].RecordedAt,
                                    },
                                }
                            )
                        )
                )
                .OrderBy(line => line.RecordedAt)
                .Select(line =>
                    JsonSerializer.Serialize(line.Line, LedgerStoreJsonContext.Default.ExportLine)
                );

            var temporary = $"{path}.tmp";

            File.WriteAllLines(temporary, lines);
            File.Move(temporary, path, overwrite: true);
        }
    }

    public void Dispose() => _connection.Dispose();

    private LedgerContext Context() => new(_options);

    private RecordOutcome Add(LedgerContext context, RunRecord given)
    {
        var run = RunValidation.Normalize(given);

        if (RunValidation.Refusal(run) is { } refusal)
            return refusal;

        var row = RunRow.From(run);

        context.Runs.Add(row);
        context.SaveChanges();
        _snapshot = null;

        return new RecordOutcome.Recorded(row.Id);
    }

    private static long? LatestRunId(LedgerContext context, string song) =>
        context
            .Runs.Where(run => run.Song == song)
            .OrderByDescending(run => run.RecordedAt)
            .Select(run => (long?)run.Id)
            .FirstOrDefault();

    /// <summary>Every run and restatement, without the evidence, for the lookups.</summary>
    private KeyLedger Load()
    {
        using var context = Context();

        var runs = context
            .Runs.AsNoTracking()
            .Select(run => new
            {
                run.Id,
                run.RecordedAt,
                run.Song,
                run.Artist,
                run.Title,
                run.SourceUrl,
                run.Confidence,
                run.DecidedBy,
                run.Tonic,
                run.Mode,
                run.Mixed,
                run.OldBpm,
                run.Sections,
            })
            .AsEnumerable()
            .ToDictionary(
                row => row.Id,
                row => new LedgerRun
                {
                    Timestamp = row.RecordedAt,
                    RunId = row.Id,
                    Song = row.Song,
                    Artist = row.Artist,
                    Title = row.Title,
                    SourceUrl = row.SourceUrl,
                    Confidence = row.Confidence,
                    RecordedConfidence = row.Confidence,
                    DecidedBy = row.DecidedBy,
                    Center = row is { Tonic: { } tonic, Mode: { } mode } ? new(tonic, mode) : null,
                    Mixed = row.Mixed,
                    Bpm = row.OldBpm,
                    Sections =
                    [
                        .. row
                            .Sections.OrderBy(section => section.Position)
                            .Select(section => new Section(
                                section.Label,
                                new(section.Tonic, section.Mode),
                                section.Start
                            )),
                    ],
                }
            );

        foreach (var (id, classified) in Classified(context, runs))
            runs[id] = runs[id] with { Sections = classified };

        foreach (var (id, basis) in VerdictBasisReader.Read(context, runs, EarCounts))
            runs[id] = runs[id] with { Basis = basis, Confidence = basis.Confidence };

        var restated = context
            .Restatements.AsNoTracking()
            .AsEnumerable()
            .Select(restatement =>
                runs[restatement.RunId] with
                {
                    Timestamp = restatement.RecordedAt,
                    SourceUrl = restatement.SourceUrl,
                    JudgedOnUrl = runs[restatement.RunId].SourceUrl,
                    Restates = runs[restatement.RunId].Timestamp,
                }
            );

        return new KeyLedger([.. runs.Values.Concat(restated).OrderBy(run => run.Timestamp)]);
    }

    /// <summary>The sections of each run that has one outside its primary center, marked with what supports it (ADR 0095).</summary>
    private static List<(long Id, IReadOnlyList<Section> Sections)> Classified(
        LedgerContext context,
        Dictionary<long, LedgerRun> runs
    )
    {
        var ids = runs.Where(pair =>
                pair.Value is { Center: { } center, Sections: { Count: > 0 } sections }
                && sections.Any(section => section.Center.Collapsed != center.Collapsed)
            )
            .Select(pair => pair.Key)
            .ToList();

        return
        [
            .. context
                .Runs.AsNoTracking()
                .Where(run => ids.Contains(run.Id))
                .AsEnumerable()
                .Select(run => (run.Id, SectionSupports.Classify(run.ToRecord()))),
        ];
    }

    private static string ConnectionString(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            // Pooling would hold the file open after a dispose, and a backup's copy with it.
            Pooling = false,
        }.ToString();
}

internal sealed record ExportLine
{
    public RunRecord? Run { get; init; }

    /// <summary>The detectors' report, as JSON rather than a string of it.</summary>
    public JsonElement? Evidence { get; init; }

    /// <summary>What the lookup found, as JSON rather than a string of it.</summary>
    public JsonElement? Lookups { get; init; }

    public ExportedRestatement? Restatement { get; init; }
}

internal sealed record ExportedRestatement
{
    public required DateTimeOffset RecordedAt { get; init; }
    public required string Song { get; init; }
    public required string SourceUrl { get; init; }

    /// <summary>When the run whose verdict this carries over was recorded.</summary>
    public required DateTimeOffset Restates { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true
)]
[JsonSerializable(typeof(ExportLine))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class LedgerStoreJsonContext : JsonSerializerContext { }
