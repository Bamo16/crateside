using Crateside.Core;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Plans;
using Crateside.Core.Playback;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;

namespace Crateside.Tests.Playback;

public sealed class PlayableFilesTests : IDisposable
{
    private const string TrackKey = "dQw4w9WgXcQ";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private string Staging => Path.Combine(_root, "Staging");
    private string Library => Path.Combine(_root, "Library");
    private string Working => Path.Combine(_root, "working");

    public PlayableFilesTests()
    {
        Directory.CreateDirectory(Staging);
        Directory.CreateDirectory(Library);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private PlayableFiles Files =>
        new(
            new SourceIndex(
                new WorkingSet(new CratesidePaths { WorkingFolder = Working }),
                Path.Combine(_root, "source-index.json")
            ),
            new CratesidePaths { StagingFolder = Staging, LibraryFolder = Library },
            _offsets
        );

    private readonly SourceOffsetStore _offsets = new();

    private static string Touch(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, [1]);

        return path;
    }

    private static TrackRow Row(params TrackSample[] samples) =>
        new()
        {
            TrackKey = TrackKey,
            Title = "Artist - Song",
            Samples = samples,
        };

    private static TrackSample Stem(string path, string label, StemKind kind = StemKind.Preset) =>
        new()
        {
            Path = path,
            Label = label,
            Kind = kind,
        };

    private (PlayableFiles Files, SwapOffers Swaps, string File) SwapWaiting(OffsetReading reading)
    {
        var paths = new CratesidePaths
        {
            StagingFolder = Staging,
            LibraryFolder = Library,
            SwapCandidatesFolder = Path.Combine(_root, "swap-candidates"),
        };
        var file = Touch(Path.Combine(paths.SwapCandidatesFolder, "kvxwWnyc8R0"), "new.m4a");
        var swaps = new SwapOffers(null!, null!, null!, paths, null!, null!, TimeProvider.System);

        swaps.Put(
            new SwapOffer(
                TrackKey,
                "kvxwWnyc8R0",
                "https://music.youtube.com/watch?v=kvxwWnyc8R0",
                file,
                "mix.m4a",
                reading,
                null,
                WavePeaks.OfDecoded(new DecodedAudio([0.5f, 0.5f], 1, 44_100), 10),
                DateTimeOffset.UtcNow
            )
        );

        return (
            new PlayableFiles(
                new SourceIndex(
                    new WorkingSet(new CratesidePaths { WorkingFolder = Working }),
                    Path.Combine(_root, "source-index.json")
                ),
                paths,
                _offsets,
                swaps: swaps
            ),
            swaps,
            file
        );
    }

    [Fact]
    public void A_swaps_new_file_that_lines_up_is_offered_at_its_measured_offset_until_the_swap_is_answered()
    {
        var (files, swaps, file) = SwapWaiting(
            new OffsetReading
            {
                Verdict = OffsetVerdict.Aligned,
                SampleRate = 44_100,
                WindowSeconds = 5,
                Offset = -441,
            }
        );
        var row = Row();

        var candidate = Assert.Single(files.Of(row));

        Assert.Equal(
            (SwapOffers.PlayableId, file, PlayableKind.AddedSource, -0.01, true),
            (
                candidate.Id,
                candidate.Path,
                candidate.Kind,
                candidate.OffsetSeconds,
                candidate.IsLinedUp
            )
        );
        Assert.True(files.Serves(row, SwapOffers.PlayableId));
        Assert.Equal(file, files.Find(row, SwapOffers.PlayableId)?.Path);

        swaps.Discard(TrackKey);

        Assert.Empty(files.Of(row));
        Assert.False(files.Serves(row, SwapOffers.PlayableId));
        Assert.False(System.IO.File.Exists(file));
    }

    [Fact]
    public void A_swaps_new_file_that_does_not_line_up_can_be_heard_but_is_not_placed()
    {
        var (files, _, _) = SwapWaiting(
            new OffsetReading
            {
                Verdict = OffsetVerdict.Edit,
                SampleRate = 44_100,
                WindowSeconds = 5,
            }
        );

        var candidate = Assert.Single(files.Of(Row()));

        Assert.False(candidate.IsLinedUp);
    }

    [Fact]
    public void The_mix_comes_first_and_every_stem_on_disk_follows_by_its_label()
    {
        Touch(Path.Combine(Working, TrackKey), "source.flac");
        var vocal = Touch(Staging, "Song (Vocal - Full).flac");
        var drums = Touch(Library, "Song (Drums).flac");

        var files = Files.Of(Row(Stem(vocal, "Vocal - Full"), Stem(drums, "Drums")));

        Assert.Equal(
            ["mix", "Song (Vocal - Full).flac", "Song (Drums).flac"],
            files.Select(file => file.Id)
        );
        Assert.Equal(["Mix", "Vocal - Full", "Drums"], files.Select(file => file.Name));
    }

    [Fact]
    public void A_stem_with_no_file_on_disk_is_not_offered()
    {
        var gone = Path.Combine(Staging, "Song (Vocal - Full).flac");

        Assert.Empty(Files.Of(Row(Stem(gone, "Vocal - Full"))));
    }

    [Fact]
    public void The_warp_guide_is_offered_as_drums_and_served_where_it_is_kept()
    {
        var vocal = Touch(Staging, "Song (Vocal - Full).flac");
        var kept = Touch(Path.Combine(_root, "Drums"), "Song (Drums).flac");
        var row = Row(Stem(vocal, "Vocal - Full")) with
        {
            WarpGuidePath = Path.Combine(Staging, "Song (Drums).flac"),
        };
        var files = new PlayableFiles(
            new SourceIndex(
                new WorkingSet(new CratesidePaths { WorkingFolder = Working }),
                Path.Combine(_root, "source-index.json")
            ),
            new CratesidePaths
            {
                StagingFolder = Staging,
                LibraryFolder = Library,
                KeptWarpGuides = Path.GetDirectoryName(kept)!,
            },
            _offsets
        );

        var drums = files.Of(row).Last();

        Assert.Equal(("Song (Drums).flac", "Drums", kept), (drums.Id, drums.Name, drums.Path));
        Assert.True(PlayableFiles.Knows(row, "Song (Drums).flac"));
        Assert.Equal(kept, files.Find(row, "Song (Drums).flac")?.Path);
    }

    [Fact]
    public void A_stem_the_library_now_holds_is_found_by_its_name_whatever_folder_the_row_says()
    {
        var stale = Path.Combine(Staging, "Song (Vocal - Full).flac");
        var moved = Touch(Library, "Song (Vocal - Full).flac");

        var found = Files.Find(Row(Stem(stale, "Vocal - Full")), "Song (Vocal - Full).flac");

        Assert.Equal(moved, found?.Path);
    }

    [Fact]
    public void The_kept_source_is_the_mix_and_not_one_of_the_stems()
    {
        var kept = Touch(Library, "Song (Source).flac");

        var files = Files.Of(Row(Stem(kept, "source", StemKind.Source)));

        Assert.Equal(["mix"], files.Select(file => file.Id));
        Assert.Equal(kept, files[0].Path);
    }

    [Fact]
    public void The_kept_source_file_is_the_mix_but_a_stem_or_an_added_sources_file_is_not()
    {
        var kept = Touch(Library, "Song (Source).flac");
        var vocal = Touch(Staging, "Song (Vocal - Full).flac");
        var acapella = Touch(Library, "Song (Acapella).flac");
        var row = RowWithAdded(
            [(Acapella, "Acapella")],
            Stem(kept, "Source", StemKind.Source),
            Stem(vocal, "Vocal - Full"),
            Added(acapella, "Acapella", Acapella)
        );

        Assert.True(PlayableFiles.IsMixCopy(row, kept));
        Assert.False(PlayableFiles.IsMixCopy(row, vocal));
        Assert.False(PlayableFiles.IsMixCopy(row, acapella));
        Assert.False(PlayableFiles.IsMixCopy(Row(Stem(vocal, "Vocal - Full")), vocal));
    }

    [Fact]
    public void An_id_that_is_not_a_file_of_the_track_finds_nothing()
    {
        var vocal = Touch(Staging, "Song (Vocal - Full).flac");
        Touch(Staging, "Other.flac");

        Assert.Null(Files.Find(Row(Stem(vocal, "Vocal - Full")), "Other.flac"));
    }

    private const string Acapella = "acapellaAAA";
    private const string Instrumental = "instrumenBB";

    private static TrackRow RowWithAdded(
        IReadOnlyList<(string Key, string Label)> added,
        params TrackSample[] samples
    ) =>
        new()
        {
            TrackKey = TrackKey,
            Title = "Artist - Song",
            Samples = samples,
            Plan = StemPlan.Default with
            {
                AddedSources =
                [
                    .. added.Select(source => new AddedSource
                    {
                        TrackKey = source.Key,
                        Label = source.Label,
                    }),
                ],
            },
        };

    private static TrackSample Added(string path, string label, string key) =>
        new()
        {
            Path = path,
            Label = label,
            Kind = StemKind.Source,
            SourceTrackKey = key,
        };

    private string Measured(string key, string path, OffsetVerdict verdict, int? offset)
    {
        _offsets.Save(
            key,
            new SourceOffsetRecord(
                TrackKey,
                new FileStamp(Path.Combine(Working, "gone.flac"), 1, DateTime.UnixEpoch),
                FileStamp.Of(path)!,
                new OffsetReading
                {
                    Verdict = verdict,
                    SampleRate = 44_100,
                    WindowSeconds = 5,
                    Offset = offset,
                },
                DateTimeOffset.UnixEpoch
            )
        );

        return path;
    }

    private void MixOnDisk() => Touch(Path.Combine(Working, TrackKey), "source.flac");

    [Fact]
    public void The_list_runs_mix_then_added_sources_in_plan_order_then_stems_then_those_not_lined_up()
    {
        MixOnDisk();
        var vocal = Touch(Staging, "Song (Vocal - Full).flac");
        var acapella = Measured(
            Acapella,
            Touch(Library, "Song (Acapella).flac"),
            OffsetVerdict.Aligned,
            359_546
        );
        var instrumental = Measured(
            Instrumental,
            Touch(Library, "Song (Official Instrumental).flac"),
            OffsetVerdict.Aligned,
            19_470
        );
        var loose = Touch(Staging, "Song (Karaoke).flac");
        var row = RowWithAdded(
            [
                (Instrumental, "Official Instrumental"),
                (Acapella, "Official Acapella"),
                ("karaokeCCCC", "Karaoke"),
            ],
            Added(acapella, "Official Acapella", Acapella),
            Stem(vocal, "Vocal - Full"),
            Added(loose, "Karaoke", "karaokeCCCC"),
            Added(instrumental, "Official Instrumental", Instrumental)
        );

        var files = Files.Of(row);

        Assert.Equal(
            ["Mix", "Official Instrumental", "Official Acapella", "Vocal - Full", "Karaoke"],
            files.Select(file => file.Name)
        );
        Assert.Equal(
            [0.0, 19_470 / 44_100.0, 359_546 / 44_100.0, 0.0, 0.0],
            files.Select(file => file.OffsetSeconds)
        );
        Assert.StartsWith("shifted +", files[1].Status);
        Assert.All(files.Take(4), file => Assert.True(file.IsLinedUp));
        Assert.Equal("measuring…", files[4].NotLinedUp);
    }

    [Theory]
    [InlineData(OffsetVerdict.Edit, "cut differently from the mix")]
    [InlineData(OffsetVerdict.Drift, "runs at another speed")]
    [InlineData(OffsetVerdict.NotTheSameRecording, "doesn't line up with the mix")]
    public void A_refused_added_source_is_not_lined_up_and_says_why(
        OffsetVerdict verdict,
        string reason
    )
    {
        MixOnDisk();
        var path = Measured(Acapella, Touch(Library, "Song (Acapella).flac"), verdict, null);
        var row = RowWithAdded([(Acapella, "Acapella")], Added(path, "Acapella", Acapella));

        var file = Assert.Single(Files.Of(row), file => file.Kind is PlayableKind.AddedSource);

        Assert.Equal(reason, file.NotLinedUp);
    }

    [Fact]
    public void An_added_source_with_no_standing_measurement_is_measuring_while_the_mix_is_on_disk_and_not_measured_after()
    {
        var path = Touch(Library, "Song (Acapella).flac");
        var row = RowWithAdded([(Acapella, "Acapella")], Added(path, "Acapella", Acapella));

        Assert.Equal(
            "not measured: the mix is not on disk",
            Assert.Single(Files.Of(row)).NotLinedUp
        );

        MixOnDisk();

        Assert.Equal("measuring…", Files.Of(row).Single(file => !file.IsLinedUp).NotLinedUp);
    }

    [Fact]
    public void An_added_source_that_lined_up_stays_lined_up_after_the_mix_has_left_the_disk()
    {
        var path = Measured(
            Acapella,
            Touch(Library, "Song (Acapella).flac"),
            OffsetVerdict.Aligned,
            359_546
        );
        var row = RowWithAdded([(Acapella, "Acapella")], Added(path, "Acapella", Acapella));

        var file = Assert.Single(Files.Of(row));

        Assert.True(file.IsLinedUp);
        Assert.Equal(359_546 / 44_100.0, file.OffsetSeconds, 6);
    }

    [Fact]
    public void An_added_source_with_no_file_yet_is_not_listed()
    {
        MixOnDisk();
        var row = RowWithAdded(
            [(Acapella, "Acapella")],
            Added(Path.Combine(Staging, "Song (Acapella).flac"), "Acapella", Acapella)
        );

        Assert.Equal(["mix"], Files.Of(row).Select(file => file.Id));
    }

    [Fact]
    public void The_default_is_the_mix_else_the_first_lined_up_instrumental_and_never_a_file_that_is_not_lined_up()
    {
        var vocal = Stem(Touch(Staging, "Song (Vocal - Full).flac"), "Vocal - Full");
        var instrumental = Measured(
            Instrumental,
            Touch(Library, "Song (Official Instrumental).flac"),
            OffsetVerdict.Aligned,
            19_470
        );
        var separated = Stem(
            Touch(Staging, "Song (Instrumental - Full).flac"),
            "Instrumental - Full"
        );
        var loose = Touch(Staging, "Song (Karaoke Instrumental).flac");
        var row = RowWithAdded(
            [(Instrumental, "Official Instrumental"), ("karaokeCCCC", "Karaoke Instrumental")],
            vocal,
            separated,
            Added(loose, "Karaoke Instrumental", "karaokeCCCC"),
            Added(instrumental, "Official Instrumental", Instrumental)
        );

        Assert.Equal("Official Instrumental", PlayableFiles.DefaultOf(Files.Of(row))?.Name);
        Assert.Null(
            PlayableFiles.DefaultOf(
                Files.Of(
                    RowWithAdded(
                        [("karaokeCCCC", "Karaoke")],
                        Added(loose, "Karaoke", "karaokeCCCC")
                    )
                )
            )
        );

        MixOnDisk();

        Assert.Equal("mix", PlayableFiles.DefaultOf(Files.Of(row))?.Id);
    }

    [Fact]
    public void With_the_mix_gone_an_added_sources_kept_file_is_not_offered_or_served_as_the_mix()
    {
        var kept = Measured(
            Acapella,
            Touch(Library, "Song (Acapella).flac"),
            OffsetVerdict.Aligned,
            359_546
        );
        var row = RowWithAdded([(Acapella, "Acapella")], Added(kept, "Acapella", Acapella));

        Assert.Null(Files.MixPathOf(row));
        Assert.DoesNotContain(Files.Of(row), file => file.Id is PlayableFiles.MixId);
        Assert.Null(Files.Find(row, PlayableFiles.MixId));
        Assert.Equal(kept, Files.Find(row, "Song (Acapella).flac")?.Path);
    }

    [Fact]
    public void An_added_sources_download_in_the_working_set_is_not_the_mix()
    {
        Touch(Path.Combine(Working, Acapella), "source.flac");
        var row = RowWithAdded([(Acapella, "Acapella")]);

        Assert.Null(Files.MixPathOf(row));
    }

    [Fact]
    public void The_audio_endpoint_knows_an_added_source_by_its_file_name()
    {
        var path = Touch(Library, "Song (Acapella).flac");
        var row = RowWithAdded([(Acapella, "Acapella")], Added(path, "Acapella", Acapella));

        Assert.True(PlayableFiles.Knows(row, "Song (Acapella).flac"));
        Assert.False(PlayableFiles.Knows(RowWithAdded([]), "Song (Acapella).flac"));
    }
}
