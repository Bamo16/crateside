using System.Text.Json;
using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;

namespace Crateside.Tests.Orchestration.Download;

/// <summary>ADR 0128, decisions 7 and 8: the same video fetched again, the stems cut again and replaced where they are.</summary>
public sealed class PremiumUpgradeTests : IDisposable
{
    private const string Video = "x3U22KHsrqE";
    private const string Other = "QC0BBgOdspo";
    private const string Vocal = "Vocal - Full";
    private const string Instrumental = "Instrumental - Full";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();
    private readonly CratesidePaths _paths;
    private readonly Stemforge _stemforge = new();
    private readonly Cutter _cutter = new();
    private readonly Recycles _recycles = new();
    private readonly FakeProcessProbe _probe = new();
    private Func<string, string?>? _refusal;

    public PremiumUpgradeTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_directory, "Staging"),
            LibraryFolder = Path.Combine(_directory, "Library"),
            StemsKeyIdentified = Path.Combine(_directory, "identified"),
            StemsUnresolvedKey = Path.Combine(_directory, "unresolved"),
            WorkingFolder = Path.Combine(_directory, "working"),
            ImportsFolder = Path.Combine(_directory, "imports"),
            JudgingFolder = Path.Combine(_directory, "judging"),
            PremiumFile = Path.Combine(_directory, "premium.json"),
            PremiumUpgradesFile = Path.Combine(_directory, "premium-upgrades.json"),
            PremiumUpgradesFolder = Path.Combine(_directory, "premium-upgrades"),
        };
        Directory.CreateDirectory(_paths.StagingFolder);
        Directory.CreateDirectory(_paths.LibraryFolder);
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private string Source => Path.Combine(_paths.WorkingFolder, Video, "Artist - Song.wav");

    private string Staged => Path.Combine(_paths.StagingFolder, "Artist - Song (Vocal - Full).wav");

    private string Filed =>
        Path.Combine(_paths.LibraryFolder, "Artist - Song (Instrumental - Full).wav");

    private string Kept => Path.Combine(_paths.LibraryFolder, "Artist - Song.wav");

    private WorkingSet Set => new(_paths);

    /// <summary>A new instance over the same files, as after a restart.</summary>
    private PremiumUpgrade Upgrade()
    {
        var premium = new PremiumSession(_paths, _stemforge);
        var set = Set;

        return new PremiumUpgrade(
            _paths,
            premium,
            new BelowPremium(_ledger, new TrackInstructionStore(_ledger), set, _paths),
            new DownloadRunner(_stemforge, premium: premium),
            _cutter,
            new PresetCatalogReader(_stemforge),
            set,
            _ledger,
            new DeletionLog(Path.Combine(_directory, "deletions.jsonl"), _recycles)
            {
                // As the shell does it, a read-only file going too, and nothing left in the real bin.
                Remove = path =>
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                },
                Refusal = path => _refusal?.Invoke(path),
            },
            _probe
        );
    }

    private static void Audio(
        string path,
        string format,
        string? preset = null,
        double seconds = 0.5,
        string? title = null,
        string video = Video
    )
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        TestWav.Write(path, seconds, _ => 0.1);

        using var file = TagLib.File.Create(path);
        file.Tag.Title = title;
        file.Tag.Comment =
            "stemforge/0.4.0.0"
            + (preset is null ? "" : $" | preset: {preset}")
            + $" | source: https://music.youtube.com/watch?v={video}"
            + (format is "" ? "" : $" | format-id: {format}");
        file.Save();
    }

    /// <summary>A held download, a staged vocal and a filed instrumental with warps, and a kept source, all below.</summary>
    private void Below()
    {
        Audio(Source, "251");
        Audio(Staged, "251", Vocal, title: "My title");
        Audio(Filed, "251", Instrumental);
        Audio(Kept, "251");
        File.WriteAllBytes($"{Staged}.asd", [1, 2, 3]);
        File.WriteAllBytes($"{Filed}.asd", [4, 5, 6]);
    }

    private static bool IsPremium(string path) =>
        StemTagReader.Read(path)?.Provenance?.IsPremium is true;

    private string[] Files => [Staged, Filed, Kept];

    private void AssertOldSet()
    {
        Assert.All(Files, path => Assert.True(File.Exists(path), path));
        Assert.All(Files, path => Assert.False(IsPremium(path), path));
    }

    private void AssertNewSet()
    {
        Assert.All(Files, path => Assert.True(IsPremium(path), path));
        Assert.True(IsPremium(Source));
        Assert.Equal("My title", StemTagReader.Read(Staged)!.Title);
        Assert.Equal([1, 2, 3], File.ReadAllBytes($"{Staged}.asd"));
        Assert.Equal([4, 5, 6], File.ReadAllBytes($"{Filed}.asd"));
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.tmp", SearchOption.AllDirectories));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<PremiumUpgrade> RunAsync(PremiumUpgrade? upgrade = null)
    {
        upgrade ??= Upgrade();

        while (true)
        {
            var moved = await upgrade.AdvanceAsync(Ct);

            if (upgrade.NextCut() is { } cut)
                await upgrade.CutAsync(cut.VideoId, Ct);
            else if (!moved)
                return upgrade;
        }
    }

    private static UpgradeItem Item(PremiumUpgrade upgrade) => Assert.Single(upgrade.Read().Tracks);

    [Fact]
    public async Task Nothing_starts_until_the_user_asks_and_the_count_says_what_would()
    {
        Below();
        var upgrade = Upgrade();

        Assert.False(await upgrade.AdvanceAsync(Ct));
        var view = upgrade.Read();

        var track = Assert.Single(view.Below);
        Assert.Equal((Video, 3, 2), (track.TrackKey, track.Files, track.Passes));
        Assert.True(track.InLibrary);
        Assert.Equal(265, view.EstimateSeconds);
        Assert.Empty(_stemforge.Downloads);
    }

    [Fact]
    public async Task A_file_that_records_no_format_is_not_counted()
    {
        Audio(Staged, "", Vocal);

        Assert.Empty(Upgrade().Read().Below);

        await RunAsync();
        Assert.Empty(_stemforge.Downloads);
    }

    [Fact]
    public async Task Every_file_is_replaced_where_it_is_with_its_tags_and_sidecar()
    {
        Below();
        var upgrade = Upgrade();
        upgrade.Start();

        await RunAsync(upgrade);

        AssertNewSet();
        Assert.Equal(UpgradeStep.Done, Item(upgrade).Step);
        Assert.Empty(upgrade.Read().Below);
        Assert.Contains("--require-premium", Assert.Single(_stemforge.Downloads).Arguments);
        Assert.Equal(4, _recycles.Count);
        Assert.False(Directory.Exists(Path.Combine(_paths.PremiumUpgradesFolder, Video)));
    }

    [Fact]
    public async Task A_restart_after_every_step_carries_on()
    {
        Below();
        Upgrade().Start();

        Assert.True(await Upgrade().AdvanceAsync(Ct));
        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.Equal(UpgradeStep.Cutting, Item(Upgrade()).Step);

        await Upgrade().CutAsync(Video, Ct);
        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.Equal(UpgradeStep.Replacing, Item(Upgrade()).Step);

        Assert.True(await Upgrade().AdvanceAsync(Ct));
        AssertNewSet();
        Assert.Equal((1, 1), (_stemforge.Downloads.Count, _cutter.Runs));
    }

    [Fact]
    public async Task A_stop_during_the_download_leaves_the_old_source_and_fetches_again()
    {
        Below();
        Upgrade().Start();
        _stemforge.Interrupt = true;

        await Assert.ThrowsAsync<OperationCanceledException>(() => Upgrade().AdvanceAsync(Ct));

        Assert.False(IsPremium(Source));
        AssertOldSet();
        _stemforge.Interrupt = false;
        await RunAsync();
        AssertNewSet();
    }

    [Fact]
    public async Task A_stop_during_the_cut_leaves_the_old_stems_and_cuts_again()
    {
        Below();
        Upgrade().Start();
        await Upgrade().AdvanceAsync(Ct);
        _cutter.StopAfterOneStem = true;

        await Assert.ThrowsAsync<OperationCanceledException>(() => Upgrade().CutAsync(Video, Ct));

        AssertOldSet();
        _cutter.StopAfterOneStem = false;
        await RunAsync();
        AssertNewSet();
        Assert.Equal(2, _cutter.Runs);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)] // the download, which goes with the stems
    public async Task A_stop_between_an_old_file_going_and_the_new_one_landing_is_finished(int at)
    {
        Below();
        Upgrade().Start();
        _recycles.StopAt = at;

        await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync());

        _recycles.StopAt = 0;
        await RunAsync();
        AssertNewSet();
        Assert.Equal((1, 1), (_stemforge.Downloads.Count, _cutter.Runs));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task A_failure_partway_puts_every_old_file_back_and_needs_no_second_cut(int at)
    {
        Below();
        var upgrade = Upgrade();
        upgrade.Start();
        _recycles.FailAt = at;

        await RunAsync(upgrade);

        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.Equal(UpgradeSkip.Failed, Item(upgrade).Skip);

        _recycles.FailAt = 0;
        upgrade.Start();
        await RunAsync(upgrade);
        AssertNewSet();
        Assert.Equal(1, _cutter.Runs);
    }

    [Fact]
    public async Task A_stem_open_in_live_skips_the_whole_track_and_can_be_tried_again_without_a_cut()
    {
        Below();
        var upgrade = Upgrade();
        upgrade.Start();

        using (new FileStream(Filed, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await RunAsync(upgrade);

            AssertOldSet();
            Assert.Equal(UpgradeSkip.OpenInLive, Item(upgrade).Skip);
        }

        upgrade.Start();
        await RunAsync(upgrade);

        AssertNewSet();
        Assert.Equal((1, 1), (_stemforge.Downloads.Count, _cutter.Runs));
    }

    [Fact]
    public async Task A_new_stem_of_another_length_leaves_the_warped_one_as_it_was()
    {
        Below();
        _cutter.Seconds = 0.6;
        var upgrade = Upgrade();
        upgrade.Start();

        await RunAsync(upgrade);

        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.Equal(UpgradeSkip.LengthDiffers, Item(upgrade).Skip);
    }

    [Fact]
    public async Task An_upload_without_premium_is_left_untouched_and_leaves_the_count()
    {
        Below();
        _stemforge.Refusal = ("NoPremiumLadder", "Premium");
        var upgrade = Upgrade();
        upgrade.Start();

        await RunAsync(upgrade);

        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.Equal(UpgradeSkip.NoPremium, Item(upgrade).Skip);
        Assert.Empty(Upgrade().Read().Below);
    }

    [Fact]
    public async Task A_bad_session_pauses_and_the_track_waits()
    {
        Below();
        _stemforge.Refusal = ("NotSignedIn", "NotSignedIn");
        var upgrade = Upgrade();
        upgrade.Start();

        await RunAsync(upgrade);

        AssertOldSet();
        Assert.Equal(UpgradeStep.Fetching, Item(upgrade).Step);
        Assert.False(await Upgrade().AdvanceAsync(Ct));

        _stemforge.Refusal = null;
        await new PremiumSession(_paths, _stemforge).CheckAsync(Ct);
        await RunAsync();
        AssertNewSet();
    }

    [Fact]
    public async Task A_track_with_no_stems_gets_a_new_download_only()
    {
        Audio(Source, "251");
        var upgrade = Upgrade();
        upgrade.Start(Video);

        await RunAsync(upgrade);

        Assert.True(IsPremium(Source));
        Assert.Equal(UpgradeStep.Done, Item(upgrade).Step);
        Assert.Equal(0, _cutter.Runs);
        Assert.True(Set.AcquisitionFor(Video)!.IsPremium);
    }

    [Fact]
    public async Task Stems_counted_by_their_download_alone_are_still_cut_again_once_it_is_replaced()
    {
        Audio(Source, "");
        Audio(Staged, "", Vocal);
        Set.SaveAcquisition(
            Video,
            new Acquisition { PremiumStatus = PremiumStatus.AccountNotPremium }
        );
        Upgrade().Start();

        await RunAsync();

        Assert.True(IsPremium(Staged));
        Assert.Equal(1, _cutter.Runs);
    }

    [Fact]
    public async Task A_stop_between_the_only_files_old_and_new_one_is_finished()
    {
        // A kept source and nothing else: no stem to cut, no held download.
        Audio(Kept, "251", title: "My title");
        Upgrade().Start();
        _recycles.StopAt = 1;

        await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync());

        _recycles.StopAt = 0;
        await RunAsync();
        Assert.True(File.Exists(Kept));
        Assert.True(IsPremium(Kept));
        Assert.Equal("My title", StemTagReader.Read(Kept)!.Title);
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_file_renamed_after_a_skip_is_replaced_under_its_new_name()
    {
        Below();
        var upgrade = Upgrade();
        upgrade.Start();

        using (new FileStream(Filed, FileMode.Open, FileAccess.Read, FileShare.Read))
            await RunAsync(upgrade);

        var renamed = Path.Combine(_paths.LibraryFolder, "Artist - New (Instrumental - Full).wav");
        File.Move(Filed, renamed);
        File.Move($"{Filed}.asd", $"{renamed}.asd");

        upgrade.Start();
        await RunAsync(upgrade);

        Assert.Equal(UpgradeStep.Done, Item(upgrade).Step);
        Assert.True(IsPremium(renamed));
        Assert.True(IsPremium(Staged));
    }

    [Fact]
    public async Task A_kept_source_keeps_the_type_it_was_given()
    {
        Below();
        Assert.True(SampleTyping.TryWrite(Kept, SampleType.Instrumental, out _));
        Upgrade().Start();

        await RunAsync();

        var provenance = StemTagReader.Read(Kept)!.Provenance!;
        Assert.True(provenance.IsPremium);
        Assert.Equal(SampleType.Instrumental, provenance.Type);
    }

    [Fact]
    public async Task A_read_only_stem_is_replaced_and_leaves_nothing_beside_it()
    {
        Below();
        File.SetAttributes(Staged, FileAttributes.ReadOnly);
        var upgrade = Upgrade();
        upgrade.Start();

        try
        {
            await RunAsync(upgrade);

            Assert.Equal(UpgradeStep.Done, Item(upgrade).Step);
            AssertNewSet();
        }
        finally
        {
            foreach (
                var file in Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories)
            )
                File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_replaced_when_a_file_could_not_be_recycled(bool source)
    {
        Below();
        var held = source ? Source : Filed;
        _refusal = path => path == held ? "the Recycle Bin is off for this drive" : null;
        var upgrade = Upgrade();
        upgrade.Start();

        await RunAsync(upgrade);

        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.Equal(UpgradeSkip.Failed, Item(upgrade).Skip);
        Assert.Contains("Recycle Bin", Item(upgrade).Detail);

        _refusal = null;
        upgrade.Start();
        await RunAsync(upgrade);
        AssertNewSet();
        Assert.Equal(1, _cutter.Runs);
    }

    [Fact]
    public async Task A_drum_split_made_by_hand_is_left_as_it_is()
    {
        Below();
        var kick = Path.Combine(_paths.StagingFolder, "Artist - Song (Kick).wav");
        Audio(kick, "251", "MDX23C-DrumSep-aufr33-jarredou");
        var before = File.ReadAllBytes(kick);
        Upgrade().Start();

        await RunAsync();

        Assert.Equal(before, File.ReadAllBytes(kick));
        AssertNewSet();
    }

    [Fact]
    public async Task A_cut_that_fails_leaves_no_stem_to_be_taken_for_whole()
    {
        Below();
        var upgrade = Upgrade();
        upgrade.Start();
        _cutter.Fails = true;

        await RunAsync(upgrade);

        AssertOldSet();
        _cutter.Fails = false;
        upgrade.Start();
        await RunAsync(upgrade);
        AssertNewSet();
        Assert.Equal(2, _cutter.Runs);
    }

    [Fact]
    public async Task Stop_drops_what_has_not_started_to_be_replaced()
    {
        Below();
        var upgrade = Upgrade();
        upgrade.Start();
        await upgrade.AdvanceAsync(Ct);

        Assert.Empty(upgrade.Stop().Tracks);

        AssertOldSet();
        Assert.False(IsPremium(Source));
        Assert.False(Directory.Exists(Path.Combine(_paths.PremiumUpgradesFolder, Video)));
        upgrade.Start();
        await RunAsync(upgrade);
        AssertNewSet();
    }

    [Fact]
    public async Task One_track_is_downloaded_ahead_of_the_one_being_cut_and_stop_drops_it()
    {
        Below();
        string[] others = [Other, "dQw4w9WgXcQ"];

        foreach (var (id, at) in others.Select((id, at) => (id, at)))
            Audio(
                Path.Combine(_paths.WorkingFolder, id, $"Another - Song {at}.wav"),
                "251",
                video: id
            );

        var upgrade = Upgrade();
        upgrade.Start();

        Assert.True(await upgrade.AdvanceAsync(Ct));
        // Nothing is being cut, so the one downloaded is the one ahead.
        while (upgrade.NextCut() is null && await upgrade.AdvanceAsync(Ct)) { }
        var first = upgrade.NextCut()!.VideoId;
        _cutter.During = async () =>
        {
            while (await upgrade.AdvanceAsync(Ct)) { }

            Assert.Equal(
                1,
                upgrade.Read().Tracks.Count(t => t.Step is UpgradeStep.Cutting && !t.Busy)
                    + upgrade.Read().Tracks.Count(t => t.Step is UpgradeStep.Replacing)
            );
            var left = upgrade.Stop().Tracks;
            Assert.Equal(first, Assert.Single(left, t => t.IsActive).VideoId);
        };

        await upgrade.CutAsync(first, Ct);
    }

    [Fact]
    public async Task A_cut_still_running_after_a_restart_holds_the_gpu()
    {
        Below();
        Upgrade().Start();
        await Upgrade().AdvanceAsync(Ct);
        _probe.Running[4242] = DateTimeOffset.UnixEpoch;
        _cutter.StopAfterOneStem = true;

        await Assert.ThrowsAsync<OperationCanceledException>(() => Upgrade().CutAsync(Video, Ct));

        Assert.True(Upgrade().HoldsGpu());
    }

    [Fact]
    public void With_non_premium_chosen_nothing_is_counted_or_started()
    {
        Below();
        new PremiumSession(_paths, _stemforge).Choose(PremiumAudio.NonPremium);
        var view = Upgrade().Start();

        Assert.False(view.Available);
        Assert.Empty(view.Below);
        Assert.Empty(view.Tracks);
    }

    /// <summary>Counts the files recycled, and stops or fails as told, just after one has gone.</summary>
    private sealed class Recycles : TimeProvider
    {
        public int Count { get; private set; }

        public int StopAt { get; set; }

        public int FailAt { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            Count++;

            if (Count == StopAt)
                throw new OperationCanceledException("stopped");

            if (Count == FailAt)
                throw new IOException("the disk said no");

            return DateTimeOffset.UnixEpoch;
        }
    }

    private sealed class Cutter : ISourceCutter
    {
        public int Runs { get; private set; }

        public double Seconds { get; set; } = 0.5;

        public bool StopAfterOneStem { get; set; }

        /// <summary>Writes every stem and then fails, as a full disk can.</summary>
        public bool Fails { get; set; }

        public Func<Task>? During { get; set; }

        public async Task<SeparationResult> CutAsync(
            string source,
            string into,
            SeparationRecipe recipe,
            string trackKey,
            Action<int, DateTimeOffset> started,
            CancellationToken ct = default
        )
        {
            Runs++;
            started(4242, DateTimeOffset.UnixEpoch);

            if (During is { } during)
                await during();

            List<string> outputs = [];

            foreach (var preset in recipe.Presets)
            {
                var name = preset is "vocal_full" ? Vocal : Instrumental;
                var path = Path.Combine(into, $"Song ({name}).wav");
                Audio(path, "141", name, Seconds);
                outputs.Add(path);

                if (StopAfterOneStem)
                    throw new OperationCanceledException("stopped");
            }

            return Fails
                ? SeparationResult.Failed("there is not enough space on the disk")
                : SeparationResult.Succeeded(outputs);
        }
    }

    private sealed class Stemforge : IProcessRunner
    {
        public List<ProcessRequest> Downloads { get; } = [];

        public (string Status, string Check)? Refusal { get; set; }

        public bool Interrupt { get; set; }

        public Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken ct = default)
        {
            var args = request.Arguments.ToList();

            if (args[0] is "presets")
                return Says(
                    new[]
                    {
                        new
                        {
                            id = "vocal_full",
                            displayName = Vocal,
                            category = "Vocals",
                        },
                        new
                        {
                            id = "instrumental_full",
                            displayName = Instrumental,
                            category = "Instrumentals",
                        },
                    }
                );

            if (args[0] is "session")
                return Says(new { outcome = "Premium" });

            Downloads.Add(request);
            var into = args[args.IndexOf("--output") + 1];
            var path = Path.Combine(into, "Artist - Song.wav");

            if (Interrupt)
            {
                File.WriteAllText(path, "half");

                throw new OperationCanceledException("stopped");
            }

            if (Refusal is var (status, check))
                return Says(
                    new[]
                    {
                        new
                        {
                            succeeded = false,
                            premiumShortfall = true,
                            premiumStatus = status,
                            sessionCheck = check,
                        },
                    },
                    1
                );

            Audio(path, "141");

            return Says(new[] { new { succeeded = true, path } });
        }

        private static Task<ProcessOutcome> Says(object said, int exitCode = 0) =>
            Task.FromResult(
                new ProcessOutcome
                {
                    ExitCode = exitCode,
                    StandardOutput = JsonSerializer.Serialize(said),
                    StandardError = string.Empty,
                }
            );
    }
}
