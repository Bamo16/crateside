using AbleKit.Tags;
using Crateside.Core;
using Crateside.Core.Beats;
using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;
using Crateside.Core.Loudness;
using Crateside.Core.Marks;
using Crateside.Core.MusicBrainz;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Plans;
using Crateside.Core.Playlist;
using Crateside.Core.Samples;
using Crateside.Core.SourceOffsets;
using Crateside.Core.WorkLists;

namespace Crateside.Demo;

/// <summary>Writes the made-up library and every store crateside keeps about it under one folder (ADR 0074).</summary>
internal sealed class DemoLibrary
{
    private readonly CratesidePaths _paths;
    private readonly DateTimeOffset _now;
    private readonly SettableTimeProvider _clock;
    private readonly List<StemTagRecord> _tags = [];
    private readonly Dictionary<string, LoudnessEntry> _loudness =
    [
        with(StringComparer.OrdinalIgnoreCase),
    ];
    private readonly Dictionary<string, BeatEntry> _beats =
    [
        with(StringComparer.OrdinalIgnoreCase),
    ];

    public DemoLibrary(string root, DateTimeOffset now)
    {
        _paths = new CratesidePaths { DataRoot = root };
        _now = now;
        _clock = new SettableTimeProvider(now);
    }

    public void Write()
    {
        using var index = new LiveIndex(_paths.AbletonIndex);

        foreach (var track in DemoCast.All)
        {
            if (track.HasStems)
                WriteStems(track, index);
        }

        using (var ledger = new LedgerStore(_paths, _clock))
        {
            WriteLedger(ledger);
            WriteSongRecords(ledger);
            WriteIntake(ledger);
            WriteAddedSources(ledger);
        }

        WriteJobs();
        WriteNames();
        WriteReadings();
    }

    private DateTimeOffset StartOf(DemoTrack track) => _now - TimeSpan.FromHours(track.HoursAgo);

    private void WriteStems(DemoTrack track, LiveIndex index)
    {
        var folder = track.Stage switch
        {
            DemoStage.Library => _paths.LibraryFolder,
            DemoStage.Parked => _paths.StemsUnresolvedKey,
            _ => _paths.StagingFolder,
        };
        var landed = StartOf(track) + TimeSpan.FromMinutes(14);
        var keywords = KeywordsOf(track);
        List<TagAssignment> tags = [];

        Directory.CreateDirectory(folder);

        foreach (var stem in Enum.GetValues<DemoStem>())
        {
            var fileName = $"{track.Name} ({DemoAudio.Label(stem)}).flac";
            var path = Path.Combine(folder, fileName);
            var comment = Provenance(track, stem, landed);
            var warped = track.Stage is DemoStage.Library or DemoStage.ReadyToMove;

            // Only a file whose header is read, which the warp tempo does, needs to be audio.
            if (warped)
                DemoAudio.WriteSilence(
                    path,
                    track,
                    comment,
                    DemoAudio.RealOf(track, stem is DemoStem.Vocal ? "vocal" : "instrumental")
                );
            else
                File.WriteAllBytes(path, []);

            File.SetCreationTimeUtc(path, landed.UtcDateTime);
            File.SetLastWriteTimeUtc(path, landed.UtcDateTime);

            var file = new FileInfo(path);

            if (!warped)
                _tags.Add(
                    new StemTagRecord(
                        path,
                        file.Length,
                        file.LastWriteTimeUtc,
                        track.Title,
                        track.Artist,
                        TimeSpan.FromSeconds(track.Seconds),
                        comment,
                        // A record with no year is read again from its file, which is empty here.
                        Year: 0
                    )
                );
            else
                WriteWarp(track, stem, file, landed);

            if (track.Stage is DemoStage.Parked)
                continue;

            var stemKeywords = StemKeywords(keywords, stem);

            tags.Add(new TagAssignment { RelativePath = fileName, Keywords = stemKeywords });
            index.Add(folder, fileName, stemKeywords);
        }

        // The kept source carries the song's key tags like its stems.
        if (DemoAudio.RealOf(track, "source") is not null && track.Stage is not DemoStage.Parked)
        {
            tags.Add(
                new TagAssignment { RelativePath = $"{track.Name}.flac", Keywords = keywords }
            );
            index.Add(folder, $"{track.Name}.flac", keywords);
        }

        if (tags.Count > 0)
            new FolderInfoWriter().Apply(folder, tags);

        if (track.Stage is DemoStage.Library or DemoStage.ReadyToMove)
            WriteRealExtras(track, folder, landed);
    }

    /// <summary>
    /// The song's own source (its mix) and drums warp guide, as the real files and sidecars sit beside its stems, for a song
    /// with a real recording (<see cref="DemoAudio.RealOf"/>): the warp view then has those two lanes.
    /// </summary>
    private void WriteRealExtras(DemoTrack track, string folder, DateTimeOffset landed)
    {
        foreach (
            var (role, name, preset) in new (string, string, string?)[]
            {
                ("source", track.Name, null),
                ("drums", $"{track.Name} (Drums)", "Drums"),
            }
        )
        {
            if (DemoAudio.RealOf(track, role) is not { } real)
                continue;

            var path = Path.Combine(folder, $"{name}.flac");
            // A source download names no preset; the drums guide names its own.
            string[] provenance =
            [
                "stemforge/0.9.0",
                .. (preset is null ? Array.Empty<string>() : [$"preset: {preset}"]),
                "model: demo",
                $"date: {landed:yyyy-MM-dd}",
                $"source: {track.Url}",
                "format-id: 141",
            ];
            var comment = string.Join(" | ", provenance);

            DemoAudio.WriteSilence(path, track, comment, real);
            File.SetLastWriteTimeUtc(path, landed.UtcDateTime);
            CopyRealSidecar(real, path, landed);
        }
    }

    private static void CopyRealSidecar(string real, string path, DateTimeOffset landed)
    {
        File.Copy($"{real}.asd", $"{path}.asd", overwrite: true);
        File.SetLastWriteTimeUtc($"{path}.asd", (landed + TimeSpan.FromHours(1)).UtcDateTime);
    }

    /// <summary>
    /// The showcase song's mix in its working set and four added sources: two that line up with it (an
    /// official instrumental and acapella, as the real offsets were measured), one cut differently, and
    /// one not measured yet, so the player's list and the warp view's lanes have both sections to draw.
    /// </summary>
    private void WriteAddedSources(LedgerStore ledger)
    {
        var track = DemoCast.All.First(track => track.IsShowcase);
        var landed = StartOf(track) + TimeSpan.FromMinutes(14);
        var mixFolder = Path.Combine(_paths.WorkingFolder, track.VideoId);

        Directory.CreateDirectory(mixFolder);
        Directory.CreateDirectory(_paths.LibraryFolder);

        var mix = Path.Combine(mixFolder, $"{track.Name}.flac");

        DemoAudio.WriteSilence(mix, track, Provenance(track, DemoStem.Instrumental, landed));

        AddedSource[] added =
        [
            new()
            {
                TrackKey = "DemoInstr01",
                Label = "Official Instrumental",
                Type = SampleType.Instrumental,
            },
            new()
            {
                TrackKey = "DemoAcap001",
                Label = "Official Acapella",
                Type = SampleType.Vocal,
            },
            new()
            {
                TrackKey = "DemoKara001",
                Label = "Live Version",
                Type = SampleType.Instrumental,
            },
            new()
            {
                TrackKey = "DemoStag001",
                Label = "Radio Edit",
                Type = SampleType.Instrumental,
            },
        ];
        var files = added.ToDictionary(
            source => source.TrackKey,
            source =>
            {
                var path = Path.Combine(
                    _paths.LibraryFolder,
                    $"{track.Name} ({source.Label}).flac"
                );
                var comment = string.Join(
                    " | ",
                    "stemforge/0.9.0",
                    $"date: {landed:yyyy-MM-dd}",
                    $"source: https://music.youtube.com/watch?v={source.TrackKey}",
                    "format-id: 141"
                );

                DemoAudio.WriteSilence(path, track, comment);
                File.SetLastWriteTimeUtc(path, landed.UtcDateTime);

                return path;
            }
        );
        var offsets = new SourceOffsetStore(_paths);

        foreach (
            var (key, verdict, offset) in new (string, OffsetVerdict, int?)[]
            {
                ("DemoInstr01", OffsetVerdict.Aligned, 19_470),
                ("DemoAcap001", OffsetVerdict.Aligned, 359_546),
                ("DemoKara001", OffsetVerdict.Edit, null),
            }
        )
        {
            if (verdict is OffsetVerdict.Aligned)
            {
                var sidecar = $"{files[key]}.asd";

                DemoAudio
                    .Sidecar(track, DemoStem.Instrumental, 1, new FileInfo(files[key]).Length)
                    .Write(sidecar);
                File.SetLastWriteTimeUtc(sidecar, (landed + TimeSpan.FromHours(1)).UtcDateTime);
            }

            offsets.Save(
                key,
                new SourceOffsetRecord(
                    track.VideoId,
                    FileStamp.Of(mix)!,
                    FileStamp.Of(files[key])!,
                    new OffsetReading
                    {
                        Verdict = verdict,
                        SampleRate = 44_100,
                        WindowSeconds = 5,
                        Offset = offset,
                    },
                    _now
                )
            );
        }

        foreach (var source in added)
            ledger.Restate(track.VideoId, $"https://music.youtube.com/watch?v={source.TrackKey}");

        new TrackInstructionStore(ledger).SetPlan(
            track.VideoId,
            StemPlan.Default with
            {
                AddedSources = [.. added],
            }
        );
    }

    private static string Provenance(DemoTrack track, DemoStem stem, DateTimeOffset at) =>
        string.Join(
            " | ",
            "stemforge/0.9.0",
            $"preset: {DemoAudio.Label(stem)}",
            "model: demo",
            $"date: {at:yyyy-MM-dd}",
            $"source: {track.Url}",
            "format-id: 141"
        );

    private static List<string> KeywordsOf(DemoTrack track)
    {
        List<string> keywords = [];

        if (track.Genre is { } genre)
            keywords.Add(GenreVocabulary.Keyword(genre));

        if (track.Familiarity is { } familiarity)
            keywords.Add(FamiliarityVocabulary.Keyword(familiarity));

        if (TonalCenter.FromKey(track.TaggedKey) is { } center)
        {
            keywords.Add($"Key|{center.Tonic.Replace('#', '♯')}");
            keywords.Add($"Key|{(TonalCenter.IsMajor(center.Mode) ? "Major" : "Minor")}");
        }

        return keywords;
    }

    private static List<string> StemKeywords(List<string> keywords, DemoStem stem) =>
        [.. keywords, $"Type|{stem}"];

    private void WriteLedger(LedgerStore ledger)
    {
        foreach (var track in DemoCast.All.Where(track => track.HasVerdict))
            ledger.Record(
                DemoRuns.For(track, track.Verdict!, StartOf(track) + TimeSpan.FromMinutes(11))
            );
    }

    private void WriteIntake(LedgerStore ledger)
    {
        var intake = new IntakeStore(ledger);

        intake.Record([
            .. DemoCast.All.Select(track => new WorkItem
            {
                TrackKey = track.VideoId,
                Title = track.Title,
                ChannelTitle = $"{track.Artist} - Topic",
                AddedAt = StartOf(track),
                PremiumOutlook = PremiumOutlook.ArtTrack,
            }),
        ]);
        intake.MarkRemovalAttempted(
            DemoCast
                .All.Where(track => track.Stage is not DemoStage.Waiting)
                .Select(track => track.VideoId),
            _now
        );
    }

    private void WriteJobs()
    {
        var jobs = new JobStore(_paths, _clock);
        var notes = new StageNotes(_paths, _clock);
        var actions = new ActionLog(_paths, _clock);

        var demo = DemoJobs.Timeline(DemoCast.All, _now).ToList();

        // First in the file, so Latest activity, which reads the end of it, shows the demo tracks.
        foreach (
            var step in DemoJobs
                .History(demo, _now)
                .OrderBy(step => step.At)
                .Concat(demo.OrderBy(step => step.At))
        )
        {
            _clock.Set(step.At);

            if (step.Note is { } note)
                notes.Record(step.VideoId, note.Pass, note.Summary);
            else if (step.Action is { } action)
                actions.Record(step.VideoId, action.Kind, action.Detail);
            else
                jobs.Record(
                    step.VideoId,
                    step.Stage,
                    step.Status,
                    error: step.Error,
                    heldUntil: step.HeldUntil,
                    summary: step.Summary
                );
        }
    }

    private void WriteNames()
    {
        var names = new ResolvedNameStore(_paths);

        foreach (var track in DemoCast.All.Where(track => !track.HasVerdict))
            names.Save(
                track.VideoId,
                new ResolvedName { DisplayTitle = track.Name, BaseName = track.Name }
            );
    }

    private void WriteWarp(DemoTrack track, DemoStem stem, FileInfo file, DateTimeOffset landed)
    {
        var lufs =
            stem is DemoStem.Instrumental
                ? track.InstrumentalLufs ?? -16.5 + Spread(track, 0) * 1.8
                : track.VocalLufs ?? -21 + Spread(track, 1) * 2.2;
        var sidecar = $"{file.FullName}.asd";

        if (DemoAudio.RealOf(track, stem is DemoStem.Vocal ? "vocal" : "instrumental") is { } real)
        {
            CopyRealSidecar(real, file.FullName, landed);
        }
        else
        {
            DemoAudio
                .Sidecar(track, stem, Math.Pow(10, (-14 - lufs) / 20), file.Length)
                .Write(sidecar);
            File.SetLastWriteTimeUtc(sidecar, (landed + TimeSpan.FromHours(1)).UtcDateTime);
        }

        _loudness[file.FullName] = new LoudnessEntry(
            new LoudnessStamp(file.Length, file.LastWriteTimeUtc),
            new LoudnessReading(Math.Round(lufs, 1))
        );

        if (stem is DemoStem.Instrumental && DemoAudio.Reading(track) is { } reading)
            _beats[file.FullName] = new BeatEntry(BeatStamp.Of(file), null, reading);
    }

    /// <summary>A steady figure from the track, so loudness differs from song to song without a random draw.</summary>
    private static double Spread(DemoTrack track, int salt) =>
        (track.VideoId.Sum(letter => letter) + salt) % 40 / 10.0;

    /// <summary>Seeds what the app keeps after reading audio, in place of reading it.</summary>
    private void WriteReadings()
    {
        StemTagJsonContext.Default.StemTagFile.WriteFile(
            _paths.StemTagCache,
            new StemTagFile(_tags)
        );
        LoudnessJsonContext.Default.LoudnessFile.WriteFile(
            _paths.LoudnessCache,
            new LoudnessFile(1, _loudness)
        );
        BeatJsonContext.Default.BeatFile.WriteFile(_paths.BeatCache, new BeatFile(2, _beats));
    }

    private void WriteSongRecords(LedgerStore ledger)
    {
        var genres = new GenreStore(ledger);
        var familiarity = new FamiliarityStore(ledger);
        var marks = new TrackMarkStore(ledger);

        var fills = new ReleaseFillStore(ledger);
        var covers = Environment.GetEnvironmentVariable("CRATESIDE_DEMO_COVERS") ?? "";

        foreach (var track in DemoCast.All)
        {
            // A song with no audio on disk has no file to take a cover from: keep the real one the way a release fill does.
            var cover = Path.Combine(covers, $"{track.VideoId}.jpg");

            if (
                track.Stage is not (DemoStage.Library or DemoStage.ReadyToMove)
                && File.Exists(cover)
            )
            {
                var fileName = ReleaseLookup.CoverFileName(track.VideoId);

                Directory.CreateDirectory(_paths.CoversFolder);
                File.Copy(cover, Path.Combine(_paths.CoversFolder, fileName), overwrite: true);
                fills.Record(
                    new ReleaseFill(
                        track.VideoId,
                        ReleaseFillOutcome.Filled,
                        _now,
                        0,
                        CoverFile: fileName
                    )
                );
            }

            var song = track.HasVerdict ? track.Song : track.VideoId;
            var at = StartOf(track) + TimeSpan.FromMinutes(12);

            if (track.Reading is { } reading)
            {
                WriteReading(genres, familiarity, song, reading, at);
                continue;
            }

            if (track.Genre is { } suggested)
                genres.Hear(song, new GenreHearing([suggested.ToLowerInvariant()], null), at);

            if (
                track is { Genre: { } genre, HasStems: true }
                && track.Stage is not DemoStage.Parked
            )
                genres.Choose(song, genre);

            var (listeners, pageviews) = track switch
            {
                { Familiarity: "Mainstream" } => (50_000, 90_000),
                { Familiarity: "Obscure" } => (300, 0),
                _ => (5_000, 2_000),
            };

            familiarity.Measure(
                song,
                new FamiliarityReading(listeners, pageviews, null),
                at,
                FamiliarityLookup.Version
            );

            if (track.Familiarity is { } settled && track.HasStems)
                familiarity.Settle(song, settled);
        }

        marks.Set(DemoCast.All[0].Song, TrackMark.ChangesKey, marked: true);
    }

    private static void WriteReading(
        GenreStore genres,
        FamiliarityStore familiarity,
        string song,
        SongReading reading,
        DateTimeOffset at
    )
    {
        genres.Hear(song, new GenreHearing(reading.Heard, reading.RecordingMbid), at);

        foreach (var genre in reading.Mine)
            genres.Choose(song, genre);

        genres.MarkTagged([(song, reading.GenreTagged)]);
        familiarity.Measure(
            song,
            new FamiliarityReading(reading.Listeners, reading.Pageviews, reading.WikidataItem),
            at,
            FamiliarityLookup.Version
        );

        if (reading.Settled is { } settled)
            familiarity.Settle(song, settled);

        familiarity.MarkTagged([.. reading.FamiliarityTagged.Select(value => (song, value))]);
    }
}
