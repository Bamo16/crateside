using AbleKit.Sets;
using AbleKit.Tags;
using Crateside.Core.Ableton;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Staging;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;

namespace Crateside.Tests.Orchestration.Edits;

/// <summary>Changing which files a track has, without judging it again.</summary>
public sealed class StemRecutTests : IDisposable
{
    private const string Video = "aaaaaaaaaaa";

    private static readonly PresetCatalog Catalog = PresetCatalogReader.Parse(
        """
        [
          {"id":"vocal_full","displayName":"Vocal - Full","category":"Vocals"},
          {"id":"instrumental_full","displayName":"Instrumental - Full","category":"Instrumentals"},
          {"id":"instrumental_clean","displayName":"Instrumental - Clean","category":"Instrumentals"}
        ]
        """
    );

    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly string _staging;
    private readonly string _working;

    public StemRecutTests()
    {
        _staging = Path.Combine(_root, "Staging");
        _working = Path.Combine(_root, "working");

        Directory.CreateDirectory(_staging);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    private JobStore Jobs() => new(Path.Combine(_root, "jobs.jsonl"));

    private TrackInstructionStore Settings() => new(_ledger);

    /// <summary>A working set holding source audio for the track, as one still in staging has.</summary>
    private WorkingSet WorkingSetWithSource()
    {
        var set = new WorkingSet(_working);
        var folder = set.Prepare(Video);

        File.WriteAllText(Path.Combine(folder, "Rob Dougan - Furious Angels.opus"), "audio");

        return set;
    }

    private readonly List<StagedFile> _staged = [];

    private ListedStagedFiles Staged() => new(() => _staged);

    private string Stage(string preset = "")
    {
        var name = preset is { Length: > 0 }
            ? $"Rob Dougan - Furious Angels ({preset}).flac"
            : "Rob Dougan - Furious Angels.flac";

        var path = Path.Combine(_staging, name);

        File.WriteAllText(path, "stem");
        _staged.Add(
            new StagedFile
            {
                Path = path,
                FileName = name,
                Preset = preset is { Length: > 0 } ? preset : null,
            }
        );

        return path;
    }

    private StemRecut Recut(
        TrackInstructionStore? settings = null,
        SourceOffsetStore? offsets = null
    ) =>
        new(
            settings ?? Settings(),
            WorkingSetWithSource(),
            Staged(),
            TimeProvider.System,
            offsets: offsets
        );

    private SourceOffsetStore Measured(string key, OffsetVerdict verdict)
    {
        var mix = Path.Combine(_root, "mix.flac");
        var source = Path.Combine(_root, $"{key}.flac");

        File.WriteAllText(mix, "mix");
        File.WriteAllText(source, "source");

        var store = new SourceOffsetStore();

        store.Save(
            key,
            new SourceOffsetRecord(
                key,
                FileStamp.Of(mix)!,
                FileStamp.Of(source)!,
                new OffsetReading
                {
                    Verdict = verdict,
                    SampleRate = 44_100,
                    WindowSeconds = 5,
                    Offset = verdict is OffsetVerdict.Aligned ? 19_470 : null,
                },
                TimeProvider.System.GetUtcNow()
            )
        );

        return store;
    }

    [Fact]
    public void It_refuses_when_nothing_of_the_track_is_staged()
    {
        var plan = Recut().PlanFor(Video, StemPlan.Default, Catalog);

        Assert.False(plan.IsPossible);
        Assert.Contains("Staging", plan.Refusal);
    }

    [Fact]
    public void A_source_can_be_added_to_a_track_whose_stems_already_left_for_the_library()
    {
        // Everything is in the library, and only a copy of the source is asked for.
        var known = StemInventory.Of(
            [
                new StemOnDisk
                {
                    Path = "M:/Vocal - Full.flac",
                    Root = "M:/",
                    Preset = "Vocal - Full",
                },
                new StemOnDisk
                {
                    Path = "M:/Instrumental - Full.flac",
                    Root = "M:/",
                    Preset = "Instrumental - Full",
                },
            ],
            Catalog
        );

        var wanted = StemPlan.Default with { KeepSource = true };

        var plan = Recut().PlanFor(Video, wanted, Catalog, known);

        Assert.True(plan.IsPossible);
        Assert.Empty(plan.Recipe.Presets);
        Assert.True(plan.Recipe.KeepSource);
        Assert.Empty(plan.Removing);
    }

    [Fact]
    public void A_library_preset_the_plan_drops_is_offered_for_deletion_with_the_sets_that_use_it()
    {
        Stage("Instrumental - Full");

        var library = Path.Combine(_root, "Library", "Vocal - Full.flac");
        var known = StemInventory.Of(
            [
                new StemOnDisk
                {
                    Path = library,
                    Root = Path.GetDirectoryName(library)!,
                    Preset = "Vocal - Full",
                },
            ],
            Catalog
        );
        var wanted = new StemPlan { Presets = ["instrumental_full"] };

        var plan = new StemRecut(
            Settings(),
            WorkingSetWithSource(),
            Staged(),
            TimeProvider.System,
            setLinks: new SetsNamed("Night Set")
        ).PlanFor(Video, wanted, Catalog, known);

        Assert.Equal(library, Assert.Single(plan.Removing).File.Path);
        Assert.Equal(1, plan.InLibrary);
        Assert.Equal(["Night Set"], plan.Sets);
    }

    [Fact]
    public void Switching_to_the_instrumental_recipe_offers_the_library_vocal_and_instrumental_for_deletion()
    {
        var library = Path.Combine(_root, "Library");
        var known = StemInventory.Of(
            [
                .. new[] { "Vocal - Full", "Instrumental - Full" }.Select(preset => new StemOnDisk
                {
                    Path = Path.Combine(library, $"{preset}.flac"),
                    Root = library,
                    Preset = preset,
                }),
            ],
            Catalog
        );

        var plan = new StemRecut(
            Settings(),
            WorkingSetWithSource(),
            Staged(),
            TimeProvider.System,
            setLinks: new SetsNamed("Night Set")
        ).PlanFor(
            Video,
            StemPicker.SwitchingToInstrumental(
                new StemPlan { Presets = ["vocal_full", "instrumental_full"] }
            ),
            Catalog,
            known
        );

        Assert.Equal(2, plan.Removing.Count);
        Assert.Equal(2, plan.InLibrary);
        Assert.Equal(["Night Set"], plan.Sets);
    }

    [Fact]
    public void A_library_preset_the_plan_keeps_is_never_offered_for_deletion()
    {
        Stage("Instrumental - Full");

        var known = StemInventory.Of(
            [
                new StemOnDisk
                {
                    Path = "M:/Vocal - Full.flac",
                    Root = "M:/",
                    Preset = "Vocal - Full",
                },
            ],
            Catalog
        );
        var wanted = new StemPlan { Presets = ["instrumental_full", "vocal_full"] };

        var plan = Recut().PlanFor(Video, wanted, Catalog, known);

        Assert.Empty(plan.Removing);
        Assert.Equal(0, plan.InLibrary);
    }

    [Fact]
    public void Dropping_Bye_Bye_Byes_vocal_names_the_mashup_that_uses_it()
    {
        var paths = RealPaths.Create();
        var library = RealPaths.Library();
        var vocal = Path.Combine(library, "NSYNC - Bye Bye Bye (Vocal - Full).flac");
        var instrumental = Path.Combine(library, "NSYNC - Bye Bye Bye (Instrumental - Full).flac");
        Assert.SkipUnless(
            File.Exists(vocal) && File.Exists(instrumental),
            "Bye Bye Bye's stems are not in the library."
        );
        var known = StemInventory.Of(
            [
                new StemOnDisk
                {
                    Path = instrumental,
                    Root = library,
                    Preset = "Instrumental - Full",
                    SourceTrackKey = "fxHjlCBHuzA",
                },
                new StemOnDisk
                {
                    Path = vocal,
                    Root = library,
                    Preset = "Vocal - Full",
                    SourceTrackKey = "fxHjlCBHuzA",
                },
            ],
            Catalog,
            library
        );

        var plan = new StemRecut(
            Settings(),
            WorkingSetWithSource(),
            new ListedStagedFiles(() => []),
            TimeProvider.System,
            setLinks: new AbletonSetLinks(paths, TimeProvider.System)
        ).PlanFor("fxHjlCBHuzA", new StemPlan { Presets = ["instrumental_full"] }, Catalog, known);

        Assert.Equal(vocal, Assert.Single(plan.Removing).File.Path);
        Assert.Contains("Nineteen Ninety-Bye (1995 x NSYNC)", plan.Sets);
    }

    private sealed class SetsNamed(params string[] names) : ISetLinks
    {
        public IReadOnlyList<string> Using(IReadOnlyCollection<string> samples) =>
            samples.Count is 0 ? [] : names;

        public OpenSet ReadOpenSet() => throw new NotSupportedException();

        public SetRelink Relink(IReadOnlyList<SampleMove> moves) =>
            throw new NotSupportedException();
    }

    [Fact]
    public void It_refuses_when_the_separator_could_not_say_what_these_files_are()
    {
        Stage("Vocal - Full");

        var plan = Recut().PlanFor(Video, StemPlan.Default, PresetCatalog.Empty);

        Assert.False(plan.IsPossible);
        Assert.Contains("could not be asked", plan.Refusal);
    }

    [Fact]
    public void It_refuses_a_plan_that_asks_for_nothing()
    {
        Stage("Vocal - Full");

        var plan = Recut().PlanFor(Video, new StemPlan { Presets = [] }, Catalog);

        Assert.False(plan.IsPossible);
        Assert.Contains("keep something", plan.Refusal);
    }

    private static AddedSource Official(string key) =>
        new()
        {
            TrackKey = key,
            Label = "Official Instrumental",
            Type = SampleType.Instrumental,
        };

    private static readonly StemPlan OnlyOfficial = new()
    {
        Presets = [],
        AddedSources = [Official("bbbbbbbbbbb")],
    };

    [Fact]
    public void A_plan_keeping_only_added_sources_is_accepted_when_one_lines_up_with_the_mix()
    {
        Stage("Vocal - Full");

        var plan = Recut(offsets: Measured("bbbbbbbbbbb", OffsetVerdict.Aligned))
            .PlanFor(Video, OnlyOfficial, Catalog);

        Assert.True(plan.IsPossible);
        Assert.Single(plan.Removing);
    }

    [Theory]
    [InlineData(OffsetVerdict.Edit)]
    [InlineData(OffsetVerdict.Drift)]
    [InlineData(OffsetVerdict.NotTheSameRecording)]
    public void A_plan_keeping_only_added_sources_is_refused_when_none_lines_up_with_the_mix(
        OffsetVerdict verdict
    )
    {
        Stage("Vocal - Full");

        var plan = Recut(offsets: Measured("bbbbbbbbbbb", verdict))
            .PlanFor(Video, OnlyOfficial, Catalog);

        Assert.False(plan.IsPossible);
        Assert.Equal(
            "The official files must line up with the mix before the stems can go.",
            plan.Refusal
        );
    }

    [Fact]
    public void A_plan_keeping_only_added_sources_is_refused_while_they_are_not_measured()
    {
        Stage("Vocal - Full");

        var plan = Recut().PlanFor(Video, OnlyOfficial, Catalog);

        Assert.False(plan.IsPossible);
        Assert.Contains("must line up with the mix", plan.Refusal);
    }

    [Fact]
    public void Applying_a_plan_of_only_added_sources_removes_the_stems_and_records_the_plan()
    {
        var vocal = Stage("Vocal - Full");
        var settings = Settings();

        var outcome = Recut(settings, Measured("bbbbbbbbbbb", OffsetVerdict.Aligned))
            .Apply(Video, OnlyOfficial, Catalog);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, outcome.Removed);
        Assert.False(File.Exists(vocal));
        Assert.True(
            settings
                .Read()
                .Single(track => track.TrackKey == Video)
                .Plan?.AsksTheSameAs(OnlyOfficial)
        );
    }

    [Fact]
    public void A_plan_with_nothing_at_all_is_still_refused_even_with_offsets_measured()
    {
        Stage("Vocal - Full");

        var plan = Recut(offsets: Measured("bbbbbbbbbbb", OffsetVerdict.Aligned))
            .PlanFor(Video, new StemPlan { Presets = [] }, Catalog);

        Assert.Equal("A track has to keep something.", plan.Refusal);
    }

    [Fact]
    public void A_plan_keeping_the_source_and_added_sources_is_accepted()
    {
        Stage("Vocal - Full");
        Stage("Instrumental - Full");

        var plan = Recut()
            .PlanFor(
                Video,
                new StemPlan
                {
                    Presets = [],
                    KeepSource = true,
                    AddedSources = [Official("bbbbbbbbbbb")],
                },
                Catalog
            );

        Assert.True(plan.IsPossible);
    }

    [Fact]
    public void It_refuses_when_the_track_already_has_exactly_these_files()
    {
        Stage("Vocal - Full");
        Stage("Instrumental - Full");

        var plan = Recut().PlanFor(Video, StemPlan.Default, Catalog);

        Assert.False(plan.IsPossible);
        Assert.Contains("already has exactly these files", plan.Refusal);
    }

    [Fact]
    public void Dropping_stems_that_were_never_made_records_the_plan_and_makes_nothing()
    {
        // The source sits in the library; the stored plan still asks for the usual pair.
        var known = StemInventory.Of(
            [new StemOnDisk { Path = "M:/Rob Dougan - Furious Angels.flac", Root = "M:/" }],
            Catalog
        );
        var settings = Settings();
        var sourceOnly = new StemPlan { Presets = [], KeepSource = true };

        var plan = Recut(settings).PlanFor(Video, sourceOnly, Catalog, known);
        var outcome = Recut(settings).Apply(Video, sourceOnly, Catalog, known);

        Assert.True(plan.IsPossible);
        Assert.False(plan.MakesSomething);
        Assert.True(outcome.Succeeded);
        Assert.True(
            settings.Read().Single(track => track.TrackKey == Video).Plan?.AsksTheSameAs(sourceOnly)
        );
    }

    [Fact]
    public void A_track_whose_audio_has_gone_is_re_cut_by_fetching_it_again()
    {
        Stage("Vocal - Full");

        var recut = new StemRecut(
            Settings(),
            new WorkingSet(_working),
            Staged(),
            TimeProvider.System
        );

        var plan = recut.PlanFor(Video, StemPlan.Default, Catalog);

        Assert.True(plan.IsPossible);
        Assert.True(plan.WillRefetch);
        Assert.Contains("fetches it again", plan.AudioDetail);
    }

    [Fact]
    public void A_track_whose_audio_is_still_held_says_nothing_will_be_fetched()
    {
        Stage();

        var plan = Recut().PlanFor(Video, StemPlan.Default, Catalog);

        Assert.False(plan.WillRefetch);
        Assert.Contains("still on disk", plan.AudioDetail);
    }

    [Fact]
    public void The_recipe_is_what_the_user_asked_for_minus_what_is_already_there()
    {
        var recut = Recut();

        Assert.Equal(
            SeparationRecipe.Standard,
            recut.PlanFor(Video, StemPlan.Default, Catalog).Recipe
        );

        Stage("Vocal - Full");

        Assert.Equal(
            ["instrumental_full"],
            recut.PlanFor(Video, StemPlan.Default, Catalog).Recipe.Presets
        );
    }

    [Fact]
    public void Adding_a_preset_removes_nothing_and_leaves_the_guide_alone()
    {
        var vocal = Stage("Vocal - Full");
        var instrumental = Stage("Instrumental - Full");
        var guide = Stage("Drums - htdemucs_ft");

        var recut = Recut();
        var wanted = new StemPlan
        {
            Presets = ["vocal_full", "instrumental_full", "instrumental_clean"],
        };

        var plan = recut.PlanFor(Video, wanted, Catalog);

        Assert.True(plan.IsAdditive);
        Assert.Equal(["instrumental_clean"], plan.Recipe.Presets);
        Assert.False(plan.Recipe.ExtractDrums);

        Assert.Equal(0, recut.Apply(Video, wanted, Catalog).Removed);
        Assert.True(File.Exists(vocal));
        Assert.True(File.Exists(instrumental));
        Assert.True(File.Exists(guide));
    }

    [Fact]
    public void Dropping_a_preset_removes_only_that_file_and_records_the_new_plan()
    {
        var vocal = Stage("Vocal - Full");
        var instrumental = Stage("Instrumental - Full");
        var guide = Stage("Drums - htdemucs_ft");

        var settings = Settings();
        var wanted = new StemPlan { Presets = ["instrumental_full"] };

        var outcome = Recut(settings).Apply(Video, wanted, Catalog);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, outcome.Removed);
        Assert.False(File.Exists(vocal));
        Assert.True(File.Exists(instrumental));

        Assert.True(File.Exists(guide));

        var stored = settings.Read().Single(track => track.TrackKey == Video).Plan;

        Assert.NotNull(stored);
        Assert.True(stored.AsksTheSameAs(wanted));
    }

    [Fact]
    public void An_instrumental_release_that_turns_out_to_have_vocals_loses_its_source()
    {
        // Marked as having no vocals, and the vocals turn out to be there after all.
        var source = Stage();
        var guide = Stage("Drums - htdemucs_ft");

        var outcome = Recut().Apply(Video, StemPlan.Default, Catalog);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, outcome.Removed);
        Assert.False(File.Exists(source));

        Assert.True(File.Exists(guide));
    }

    [Fact]
    public void It_clears_Abletons_analysis_files_along_with_the_audio()
    {
        // A sidecar left behind would be picked up by the new audio under the same name.
        var source = Stage();

        File.WriteAllText(source + ".asd", "warp markers");

        Assert.True(Recut().Apply(Video, StemPlan.Default, Catalog).Succeeded);
        Assert.False(File.Exists(source + ".asd"));
    }

    [Fact]
    public void A_recycled_library_stem_leaves_no_tags_behind_for_a_later_file_of_its_name()
    {
        var library = Path.Combine(_root, "Library");
        var vocal = Path.Combine(library, "Rob Dougan - Furious Angels (Vocal - Full).flac");
        var instrumental = Path.Combine(
            library,
            "Rob Dougan - Furious Angels (Instrumental - Full).flac"
        );
        var other = Path.Combine(library, "Someone Else - Kept (Vocal - Full).flac");

        Directory.CreateDirectory(library);

        foreach (var file in new[] { vocal, instrumental, other })
            File.WriteAllText(file, "stem");

        new FolderInfoWriter().Apply(
            library,
            [
                .. new[] { vocal, instrumental, other }.Select(file => new TagAssignment
                {
                    RelativePath = Path.GetFileName(file),
                    Keywords = ["Key|A", "Key|Minor", "Type|Vocal"],
                    Collections = [2],
                }),
            ]
        );

        var known = StemInventory.Of(
            [
                .. new[] { ("Vocal - Full", vocal), ("Instrumental - Full", instrumental) }.Select(
                    stem => new StemOnDisk
                    {
                        Path = stem.Item2,
                        Root = library,
                        Preset = stem.Item1,
                    }
                ),
            ],
            Catalog
        );

        var outcome = Recut()
            .Apply(
                Video,
                StemPicker.SwitchingToInstrumental(
                    new StemPlan { Presets = ["vocal_full", "instrumental_full"] }
                ),
                Catalog,
                known
            );

        Assert.True(outcome.Succeeded, outcome.Problem);
        Assert.False(File.Exists(vocal));

        var store = new FolderInfoReader().Read(library);

        foreach (var gone in new[] { vocal, instrumental })
            Assert.False(
                store.TryGet(gone, out var tags)
                    && (tags.Keywords.Count + tags.Collections.Count) > 0,
                $"{Path.GetFileName(gone)} still carries tags"
            );

        Assert.True(store.TryGet(other, out var kept));
        Assert.Equal(["Key|A", "Key|Minor", "Type|Vocal"], kept.Keywords);
    }

    [Fact]
    public void A_stem_nobody_analyzed_is_removed_without_complaint()
    {
        Stage();

        Assert.True(Recut().Apply(Video, StemPlan.Default, Catalog).Succeeded);
    }

    [Fact]
    public void A_re_cut_is_recorded_as_a_request_and_leaves_the_job_history_alone()
    {
        Stage();

        var jobs = Jobs();
        var settings = Settings();

        jobs.Record(Video, JobStage.Separation, JobStatus.Succeeded);

        Recut(settings).Apply(Video, StemPlan.Default, Catalog);

        Assert.True(jobs.TryGet(Video, JobStage.Separation, out var separation));
        Assert.Equal(JobStatus.Succeeded, separation.Status);

        var requested = Assert.Single(settings.Read()).CutRequestedAt;

        Assert.NotNull(requested);
        Assert.True(CutRequests.OwesCut(requested, separation));
    }

    [Fact]
    public void Keeping_only_the_source_asks_for_no_GPU_and_stays_unsettled_until_a_handoff()
    {
        Stage("Vocal - Full");
        Stage("Instrumental - Full");
        Stage("Drums - htdemucs_ft");

        var settings = Settings();

        var outcome = Recut(settings)
            .Apply(Video, StemPlan.Default with { KeepSource = true }, Catalog);

        Assert.Equal(0, outcome.Recipe!.Passes);

        var requested = Assert.Single(settings.Read()).CutRequestedAt;

        Assert.False(CutRequests.IsSettled(requested, handoff: null));
    }

    [Theory]
    [InlineData(JobStage.Evidence)]
    [InlineData(JobStage.Verdict)]
    public void It_leaves_the_stages_that_cost_quota_alone(JobStage stage)
    {
        Stage();

        var jobs = Jobs();

        jobs.Record(Video, stage, JobStatus.Succeeded);

        Recut().Apply(Video, StemPlan.Default, Catalog);

        Assert.True(jobs.TryGet(Video, stage, out var job));
        Assert.Equal(JobStatus.Succeeded, job.Status);
    }

    [Fact]
    public void A_change_that_only_drops_files_asks_for_nothing()
    {
        Stage("Vocal - Full");
        Stage("Instrumental - Full");

        var settings = Settings();

        var outcome = Recut(settings)
            .Apply(Video, new StemPlan { Presets = ["instrumental_full"] }, Catalog);

        Assert.Equal(1, outcome.Removed);
        Assert.Null(Assert.Single(settings.Read()).CutRequestedAt);
    }

    [Fact]
    public void A_file_it_cannot_delete_stops_it_before_anything_is_asked_for()
    {
        Assert.SkipUnless(
            OperatingSystem.IsWindows(),
            "Only Windows refuses a file another program holds."
        );

        // Nearly always a file Ableton has open.
        Stage("Instrumental - Full");

        var held = Stage("Vocal - Full");
        var settings = Settings();
        var recut = Recut(settings);

        using (File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var outcome = recut.Apply(
                Video,
                new StemPlan { Presets = ["instrumental_full", "instrumental_clean"] },
                Catalog
            );

            Assert.False(outcome.Succeeded);
            Assert.Contains("open in Ableton", outcome.Problem);
        }

        Assert.Empty(settings.Read());
    }

    private string StageAdopted(string label)
    {
        var name = $"Rob Dougan - Furious Angels ({label}).flac";
        var path = Path.Combine(_staging, name);

        File.WriteAllText(path, "mix");
        _staged.Add(
            new StagedFile
            {
                Path = path,
                FileName = name,
                AdoptedAs = label,
            }
        );

        return path;
    }

    [Fact]
    public void A_recut_that_drops_the_source_leaves_an_adopted_sample_alone()
    {
        var source = Stage();
        var mix = StageAdopted("Instrumental - Mix");

        var wanted = new StemPlan { Presets = ["vocal_full"], KeepSource = false }.Keeping(
            new AdoptedSample { Label = "Instrumental - Mix" }
        );

        var plan = Recut().PlanFor(Video, wanted, Catalog);

        Assert.True(plan.IsPossible);
        Assert.Contains(plan.Removing, stem => stem.File.Path == source);
        Assert.DoesNotContain(plan.Removing, stem => stem.File.Path == mix);
    }

    [Fact]
    public void A_recut_removes_an_adopted_sample_once_the_plan_forgets_it()
    {
        Stage();
        var mix = StageAdopted("Instrumental - Mix");

        var wanted = new StemPlan { Presets = ["vocal_full"], KeepSource = true };

        var plan = Recut().PlanFor(Video, wanted, Catalog);

        Assert.Contains(plan.Removing, stem => stem.File.Path == mix);
    }

    [Fact]
    public void Dropping_a_kept_source_from_the_library_puts_it_back_to_cut_from_rather_than_fetching()
    {
        // The janitor swept the working copy once the library held the audio, so the kept
        // source in the library is the only premium download left (#235).
        var kept = Path.Combine(_root, "Library", "Furious Angels.flac");

        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        File.WriteAllText(kept, "premium download");

        var working = new WorkingSet(_working);
        var known = StemInventory.Of(
            [
                new StemOnDisk
                {
                    Path = kept,
                    Root = Path.GetDirectoryName(kept)!,
                    IsPremium = true,
                },
                new StemOnDisk
                {
                    Path = "M:/Instrumental - Full.flac",
                    Root = "M:/",
                    Preset = "Instrumental - Full",
                },
            ],
            Catalog
        );

        var recut = new StemRecut(
            Settings(),
            working,
            Staged(),
            TimeProvider.System,
            deletions: DeletionLog.None
        );
        var wanted = new StemPlan { Presets = ["instrumental_clean"], KeepSource = false };

        Assert.False(recut.PlanFor(Video, wanted, Catalog, known).WillRefetch);

        var outcome = recut.Apply(Video, wanted, Catalog, known);

        Assert.Null(outcome.Problem);
        Assert.True(working.TryGetSource(Video, out var source));
        Assert.Equal("premium download", File.ReadAllText(source));
        Assert.True(working.AcquisitionFor(Video)!.IsPremium);
    }
}

/// <summary>
/// How long the GPU will be busy, which is the number the confirmation has to quote.
/// </summary>
public sealed class SeparationEstimateTests
{
    [Fact]
    public void The_estimate_matches_the_two_separations_anyone_timed()
    {
        // 2:50 for one pass and 5:59 for three are the only measurements there are, and the
        // estimate is a straight line through them -- which two points cannot disagree with.
        Assert.Equal(170, SeparationRecipe.InstrumentalRelease.Estimate.TotalSeconds);
        Assert.Equal(360, SeparationRecipe.Standard.Estimate.TotalSeconds);
    }

    [Fact]
    public void A_kept_source_is_not_a_pass()
    {
        Assert.Equal(1, SeparationRecipe.InstrumentalRelease.Passes);
        Assert.Equal(1, SeparationRecipe.InstrumentalRelease.ExpectedOutputs);
    }
}
