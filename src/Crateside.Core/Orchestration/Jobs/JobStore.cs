using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Core.Orchestration.Jobs;

/// <summary>
/// crateside's record of the work it has run, in <c>%APPDATA%\crateside\jobs.jsonl</c>:
/// append-only, the latest line winning for an id.
/// </summary>
/// <param name="hub">
/// Told about every recorded change, so a page can update the one row that moved.
/// </param>
public sealed class JobStore(CratesidePaths paths, TimeProvider? time = null, StageHub? hub = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();

    internal JobStore(string path, TimeProvider? time = null, StageHub? hub = null)
        : this(new CratesidePaths { JobsFile = path }, time, hub) { }

    private Dictionary<string, TrackJob>? _cached;

    /// <summary>Where the file lives, for diagnostics and for tests to assert against.</summary>
    public string Path { get; } = paths.JobsFile;

    /// <summary>Every job crateside knows about, most recently updated first.</summary>
    public IReadOnlyList<TrackJob> All()
    {
        lock (_gate)
            return [.. Projection().Values.OrderByDescending(j => j.UpdatedAt)];
    }

    /// <summary>The current state of one job, if crateside has ever run this stage for it.</summary>
    public bool TryGet(string trackKey, JobStage stage, [NotNullWhen(true)] out TrackJob? job)
    {
        lock (_gate)
            return Projection().TryGetValue(IdFor(trackKey, stage), out job);
    }

    /// <summary>
    /// Jobs at a stage that crateside still believes are in flight. On startup this is the
    /// adoption list: anything here outlived the process that started it.
    /// </summary>
    public IReadOnlyList<TrackJob> Open(JobStage stage)
    {
        lock (_gate)
            return [.. Projection().Values.Where(j => j.Stage == stage && j.IsOpen)];
    }

    /// <summary>
    /// Puts a track a stage has given up on back in line, its strikes kept on the record.
    /// </summary>
    public TrackJob Forgive(string trackKey, JobStage stage) =>
        Record(trackKey, stage, JobStatus.Canceled, error: "put back in line by hand");

    /// <summary>
    /// Appends an update and returns the job as it now stands. The only way state changes —
    /// nothing rewrites or removes a line.
    /// </summary>
    public TrackJob Record(
        string trackKey,
        JobStage stage,
        JobStatus status,
        int? processId = null,
        DateTimeOffset? processStartedAt = null,
        string? error = null,
        bool adopted = false,
        SeparationPromise? promise = null,
        DateTimeOffset? heldUntil = null,
        string? summary = null,
        JobFacts? facts = null
    )
    {
        var update = new JobUpdate
        {
            Id = IdFor(trackKey, stage),
            TrackKey = trackKey,
            Stage = stage,
            Status = status,
            Timestamp = _time.GetUtcNow(),
            ProcessId = processId,
            ProcessStartedAt = processStartedAt,
            Error = error,
            Adopted = adopted ? true : null,
            ExpectedOutputs = promise?.ExpectedOutputs,
            Destination = promise?.Destination,
            Presets = promise?.Presets,
            HeldUntil = heldUntil,
            Summary = summary,
            Facts = facts,
        };

        TrackJob job;

        lock (_gate)
        {
            var projection = Projection();

            Append(update);

            job = projection[update.Id] = Apply(projection.GetValueOrDefault(update.Id), update);
        }

        // Outside the lock on purpose: a subscriber that reads the store would deadlock the
        // writer it is reacting to.
        hub?.Publish(new StageChange { Stage = stage, TrackKey = trackKey });

        return job;
    }

    /// <summary>Every recorded change to one track's jobs, oldest first, read off disk.</summary>
    /// <param name="owners">The tracks uploads belong to, so that lines recorded under one are the track's too.</param>
    public IReadOnlyList<JobUpdate> History(
        string trackKey,
        IReadOnlyDictionary<string, string>? owners = null,
        IReadOnlySet<string>? tracks = null
    ) =>
        [
            .. UnderTracks(ReadUpdates(), owners, tracks)
                .Where(update => update.TrackKey.Equals(trackKey, StringComparison.Ordinal)),
        ];

    /// <summary>
    /// The lines with any recorded under an upload's ID given to the track the upload belongs to,
    /// as they are read; the file stays as written. An ID that is a track of its own keeps its lines.
    /// </summary>
    public static IEnumerable<JobUpdate> UnderTracks(
        IEnumerable<JobUpdate> updates,
        IReadOnlyDictionary<string, string>? owners,
        IReadOnlySet<string>? tracks = null
    ) =>
        owners is null or { Count: 0 }
            ? updates
            : updates.Select(update =>
                owners.TryGetValue(update.TrackKey, out var owner)
                && tracks?.Contains(update.TrackKey) is not true
                    ? update with
                    {
                        TrackKey = owner,
                        Id = IdFor(owner, update.Stage),
                    }
                    : update
            );

    /// <summary>Every recorded change to every job, oldest first, read off disk.</summary>
    public IReadOnlyList<JobUpdate> Updates() => ReadUpdates();

    /// <summary>Drops the in-memory projection so the next read comes off disk again.</summary>
    public void Invalidate()
    {
        lock (_gate)
            _cached = null;
    }

    private static string IdFor(string trackKey, JobStage stage) => $"{trackKey}:{stage}";

    /// <summary>
    /// Folds one update onto what came before. Strikes accumulate here rather than being
    /// written down, so the count can never disagree with the lines it came from.
    /// </summary>
    private static TrackJob Apply(TrackJob? previous, JobUpdate update) =>
        new()
        {
            Id = update.Id,
            TrackKey = update.TrackKey,
            Stage = update.Stage,
            Status = update.Status,
            UpdatedAt = update.Timestamp,
            ProcessId = update.ProcessId,
            ProcessStartedAt = update.ProcessStartedAt,
            Error = update.Status switch
            {
                JobStatus.Failed => update.Error,
                JobStatus.Succeeded => null,
                _ => update.Error ?? previous?.Error,
            },
            HeldUntil = update.Status is JobStatus.Held ? update.HeldUntil : null,
            Strikes = (previous?.Strikes ?? 0) + (update.Status is JobStatus.Failed ? 1 : 0),
            AdoptedAt = update.Adopted is true ? update.Timestamp : null,
            Promise = update switch
            {
                { ExpectedOutputs: { } expected, Destination: { } destination } => new(
                    expected,
                    destination,
                    update.Presets
                ),
                // Carried while the job is open, so an adoption line keeps what the launch promised.
                { Status: JobStatus.Queued or JobStatus.Running } => previous?.Promise,
                _ => null,
            },
        };

    private Dictionary<string, TrackJob> Projection() => _cached ??= ReadFile();

    private Dictionary<string, TrackJob> ReadFile()
    {
        var jobs = new Dictionary<string, TrackJob>(StringComparer.Ordinal);

        foreach (var update in ReadUpdates())
            jobs[update.Id] = Apply(jobs.GetValueOrDefault(update.Id), update);

        return jobs;
    }

    private List<JobUpdate> ReadUpdates()
    {
        List<JobUpdate> updates = [];

        if (!File.Exists(Path))
            return updates;

        try
        {
            using var stream = new FileStream(
                Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var reader = new StreamReader(stream);

            while (reader.ReadLine() is { } line)
            {
                if (line.AsSpan().IsWhiteSpace())
                    continue;

                // A half-written trailing line is expected, not exceptional.
                JobUpdate? update;

                try
                {
                    update = JsonSerializer.Deserialize(line, JobsJsonContext.Default.JobUpdate);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (update is { Id.Length: > 0 })
                    updates.Add(update);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable store must not take the app down with it.
        }

        return updates;
    }

    private void Append(JobUpdate update)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);

        File.AppendAllText(
            Path,
            JsonSerializer.Serialize(update, JobsJsonContext.Default.JobUpdate)
                + Environment.NewLine
        );
    }
}

/// <summary>
/// One appended line: a single state change to a job. Lines are never edited or removed, so the
/// file is a history and <see cref="TrackJob"/> is the fold over it.
/// </summary>
public sealed record JobUpdate
{
    public required string Id { get; init; }

    [JsonPropertyName("videoId")]
    public required string TrackKey { get; init; }
    public required JobStage Stage { get; init; }
    public required JobStatus Status { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public int? ProcessId { get; init; }
    public DateTimeOffset? ProcessStartedAt { get; init; }
    public string? Error { get; init; }

    /// <summary>True on the line a restarted crateside wrote on finding the process still alive.</summary>
    public bool? Adopted { get; init; }

    /// <summary>How many files the launched separation should write; on its launch line only.</summary>
    public int? ExpectedOutputs { get; init; }

    public StemDestination? Destination { get; init; }

    /// <summary>The presets the launched separation was asked for; on its launch line only.</summary>
    public IReadOnlyList<string>? Presets { get; init; }

    /// <summary>When a held attempt will be tried again, where the endpoint said.</summary>
    public DateTimeOffset? HeldUntil { get; init; }

    /// <summary>One line on what a finished stage did, which the activity feed shows in place of "succeeded" (#170); lines written before it have none.</summary>
    public string? Summary { get; init; }

    /// <summary>The numbers <see cref="SummaryText"/> is worded from, where the stage stores them; wins over <see cref="Summary"/>.</summary>
    public JobFacts? Facts { get; init; }

    /// <summary>What the line says it did: the facts in today's words, else the stored text (a judge's old dollar figure dropped).</summary>
    [JsonIgnore]
    public string? SummaryText =>
        Facts?.Text
        ?? (
            Stage is JobStage.Verdict && Summary is { } stored
                ? LegacyJudgeText.WithoutDollars(stored)
                : Summary
        );
}
