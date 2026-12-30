using System.Text.Json.Nodes;
using Crateside.Core.Ableton;
using Crateside.Core.Audit;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Ledger;

public sealed class VerdictBasisTests
{
    private static readonly MusicKey Home = MusicKey.FromString("F# minor")!;
    private static readonly MusicKey Other = MusicKey.FromString("A major")!;

    private static BasisReadingInput Reading(
        string name,
        MusicKey? key,
        double? confidence = 0.9,
        bool? allCountsAgree = null
    ) => new(name, key, key is null ? null : confidence, allCountsAgree);

    private static BasisPageInput Page(
        string site,
        string key = "F# minor",
        SourceKind? kind = null,
        int? contributors = null,
        bool published = false
    ) => new($"https://{site}.example/x", site, kind, [key], contributors, published);

    private static VerdictBasis Derive(
        DecidedBy by = DecidedBy.Rules,
        MusicKey? keydetect = null,
        MusicKey? madmom = null,
        MusicKey? essentia = null,
        double keydetectR = 0.9,
        double madmomConfidence = 0.7,
        BasisPageInput[]? pages = null,
        bool? allCountsAgree = null
    ) =>
        VerdictBasis.Derive(
            new(
                Home,
                false,
                by,
                [
                    Reading("keydetect", keydetect, keydetectR, allCountsAgree),
                    Reading("madmom", madmom, madmomConfidence),
                    Reading("Essentia", essentia),
                ],
                pages ?? [],
                false,
                null
            )
        );

    [Fact]
    public void A_rules_verdict_on_a_page_and_two_detectors_is_high()
    {
        var basis = Derive(
            keydetect: Home,
            madmom: Home,
            pages: [Page("Hooktheory", contributors: 1)]
        );

        Assert.Equal((3, KeyConfidence.High), (basis.Row, basis.Confidence));
        Assert.Equal("page-backed", basis.Word);
        Assert.Equal("Hooktheory + keydetect + madmom, Essentia never read it", basis.Line);
    }

    [Fact]
    public void Two_gold_pages_are_high_with_no_detector()
    {
        var basis = Derive(
            pages:
            [
                Page("Hooktheory", contributors: 3),
                Page("Musicnotes", kind: SourceKind.Authoritative),
            ]
        );

        Assert.Equal((2, KeyConfidence.High), (basis.Row, basis.Confidence));
        Assert.Equal(CorpusConfidence.High, basis.Corpus);
    }

    [Fact]
    public void A_page_stating_another_key_caps_at_medium_with_two_detectors_and_otherwise_is_low()
    {
        var backed = Derive(
            keydetect: Home,
            madmom: Home,
            pages: [Page("Hooktheory", key: "A major", contributors: 1)]
        );
        var alone = Derive(
            keydetect: Home,
            pages: [Page("Hooktheory", key: "A major", contributors: 1)]
        );

        Assert.Equal((7, KeyConfidence.Medium), (backed.Row, backed.Confidence));
        Assert.Equal((8, KeyConfidence.Low), (alone.Row, alone.Confidence));
        Assert.Equal(CorpusConfidence.Disputed, alone.Corpus);
    }

    [Fact]
    public void A_bronze_page_is_shown_and_never_counted()
    {
        var basis = Derive(keydetect: Home, pages: [Page("Ultimate Guitar")]);

        Assert.Single(basis.Pages);
        Assert.Empty(basis.CountedPages);
        Assert.Equal((13, KeyConfidence.Low), (basis.Row, basis.Confidence));
        Assert.Equal("detectors only", basis.Word);
    }

    [Fact]
    public void A_judge_over_a_dissent_says_so_and_a_judge_with_backing_does_not()
    {
        var over = Derive(
            DecidedBy.Judge,
            keydetect: Home,
            madmom: Other,
            essentia: Other,
            madmomConfidence: 0.84
        );
        var backed = Derive(DecidedBy.Judge, keydetect: Home, madmom: Home, essentia: Home);

        Assert.True(over.OverDissent);
        Assert.Equal("mixed evidence", over.Word);
        Assert.Contains("madmom says A major (0.84)", over.Line);
        Assert.EndsWith("; the judge chose this key over madmom's A major", over.Line);
        Assert.EndsWith(
            "; the judge chose this key over madmom's and Essentia's A major",
            Derive(
                DecidedBy.Judge,
                keydetect: Home,
                madmom: Other,
                essentia: Other,
                madmomConfidence: 0.5
            ).Line
        );
        Assert.Equal((13, KeyConfidence.Low), (over.Row, over.Confidence));
        Assert.False(backed.OverDissent);
        Assert.Equal((9, KeyConfidence.Medium), (backed.Row, backed.Confidence));
        Assert.Equal("3 detectors, no page", backed.Line);
    }

    [Fact]
    public void A_persons_call_is_high_whatever_the_evidence_and_the_line_shows_the_dissent()
    {
        var basis = Derive(DecidedBy.Person, madmom: Other, essentia: Other, keydetect: Other);

        Assert.Equal((1, KeyConfidence.High), (basis.Row, basis.Confidence));
        Assert.Equal("your call", basis.Word);
        Assert.Equal("your call, against 3 detectors (A major)", basis.Line);
    }

    [Fact]
    public void A_verdict_with_madmom_and_essentia_unread_does_not_count_them_as_dissents()
    {
        var basis = Derive(DecidedBy.Judge, keydetect: Home);

        Assert.All(
            basis.Readings.Where(reading => reading.Name is not "keydetect"),
            reading => Assert.Equal(DetectorStance.Unread, reading.Stance)
        );
        Assert.Equal((13, KeyConfidence.Low), (basis.Row, basis.Confidence));
        Assert.Contains("madmom and Essentia never read it", basis.Line);
        Assert.True(basis.OverDissent);
    }

    [Theory]
    [InlineData(0.85, 10, KeyConfidence.Medium)]
    [InlineData(0.80, 10, KeyConfidence.Medium)]
    [InlineData(0.79, 11, KeyConfidence.Low)]
    public void Keydetect_and_one_backer_with_no_page_are_tagged_only_from_r_080(
        double r,
        int row,
        KeyConfidence confidence
    )
    {
        var basis = Derive(keydetect: Home, madmom: Home, keydetectR: r);

        Assert.Equal((row, confidence), (basis.Row, basis.Confidence));
    }

    [Theory]
    [InlineData(0.55, true, 10, KeyConfidence.Medium)]
    [InlineData(0.95, false, 11, KeyConfidence.Low)]
    public void Keydetect_and_one_backer_with_the_counts_follow_them_and_not_r(
        double r,
        bool allCountsAgree,
        int row,
        KeyConfidence confidence
    )
    {
        var basis = Derive(
            keydetect: Home,
            madmom: Home,
            keydetectR: r,
            allCountsAgree: allCountsAgree
        );

        Assert.Equal((row, confidence), (basis.Row, basis.Confidence));
    }

    [Fact]
    public void A_confident_madmom_dissent_makes_keydetect_and_a_backer_low()
    {
        var basis = Derive(keydetect: Home, essentia: Home, madmom: Other, madmomConfidence: 0.81);

        Assert.Equal((11, KeyConfidence.Low), (basis.Row, basis.Confidence));
    }

    [Fact]
    public void A_withheld_verdict_is_an_outcome_with_the_readings_in_its_line()
    {
        var basis = VerdictBasis.Derive(
            new(
                null,
                true,
                DecidedBy.Judge,
                [Reading("keydetect", Home), Reading("madmom", Other), Reading("Essentia", Other)],
                [],
                false,
                null
            )
        );

        Assert.Equal(KeyConfidence.Withheld, basis.Confidence);
        Assert.Null(basis.Word);
        Assert.Equal(
            "no single key: keydetect F# minor, madmom A major, Essentia A major",
            basis.Line
        );
    }

    [Fact]
    public void The_ear_counts_as_a_silver_page_and_bronze_in_the_corpus_confidence()
    {
        var basis = Derive(
            keydetect: Home,
            madmom: Home,
            pages:
            [
                new BasisPageInput(
                    string.Empty,
                    VerdictBasisReader.EarSite,
                    null,
                    ["F# minor"],
                    null,
                    false
                ),
            ]
        );

        Assert.Equal(PageTier.Silver, basis.Pages.Single().Tier);
        Assert.Equal((3, KeyConfidence.High), (basis.Row, basis.Confidence));
        Assert.Equal(CorpusConfidence.Low, basis.Corpus);
    }

    [Fact]
    public void The_ledger_reads_the_calculated_confidence_and_keeps_what_the_decider_wrote()
    {
        using var store = new LedgerStore(LedgerStore.InMemory, new FakeTimeProvider());
        var evidence = new JsonObject
        {
            ["algorithms"] = new JsonObject
            {
                ["ffmpeg_keydetect"] = new JsonObject { ["key"] = "F# minor", ["r"] = 0.9 },
                ["madmom"] = new JsonObject { ["key"] = "F# minor", ["confidence"] = 0.7 },
                ["essentia_edma"] = new JsonObject { ["key"] = "F# minor", ["confidence"] = 0.6 },
            },
        }.ToJsonString();

        var outcome = store.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse("2026-12-05T00:00:00+00:00"),
                Song = "a - b",
                Artist = "A",
                Title = "B",
                SourceUrl = "https://music.youtube.com/watch?v=NSLYAT7sjAA",
                Confidence = KeyConfidence.Unknown,
                Center = new("F#", DiatonicMode.Aeolian),
                Evidence = evidence,
            }
        );

        Assert.IsType<RecordOutcome.Recorded>(outcome);
        Assert.True(store.Read().TryGetLatestBySong("a - b", out var run));
        Assert.Equal(KeyConfidence.Medium, run.Confidence);
        Assert.Equal(KeyConfidence.Unknown, run.RecordedConfidence);
        Assert.Equal(9, run.Basis!.Row);
        Assert.True(run.HasTaggableKey);
    }

    [Theory]
    // Tagged before the switch-over by its own grade: stays tagged, not sure.
    [InlineData(
        "2026-10-01",
        KeyConfidence.Medium,
        0.9,
        KeyConfidence.Medium,
        true,
        "mixed evidence, not sure"
    )]
    // Recorded after it, and below the line: parks.
    [InlineData(
        "2026-12-10",
        KeyConfidence.Medium,
        0.9,
        KeyConfidence.Low,
        false,
        "mixed evidence"
    )]
    // Never tagged, being LOW when recorded: parks.
    [InlineData("2026-10-01", KeyConfidence.Low, 0.9, KeyConfidence.Low, false, "mixed evidence")]
    public void A_verdict_below_the_line_keeps_its_tag_only_when_it_was_tagged_before(
        string recorded,
        KeyConfidence grade,
        double r,
        KeyConfidence graded,
        bool tagged,
        string word
    )
    {
        using var scratch = new ScratchLedger();
        scratch.Record(recorded, grade, Keydetect(r));

        var run = scratch.Latest();

        Assert.Equal(graded, run.Confidence);
        Assert.Equal(tagged, run.HasTaggableKey);
        Assert.Equal(tagged, run.Basis!.KeptTagged);
        Assert.Equal(word, run.Basis.Word);
        Assert.Equal(tagged, run.Basis.ReadsNotSure);
        // A kept tag is in Key caveat for reading as not sure, a parked one for being LOW.
        Assert.Contains(BrowserCollection.KeyCaveat, BrowserCollections.TrackMarksFor(run));
        Assert.Equal(tagged, run.Basis.Line.StartsWith("not sure, ", StringComparison.Ordinal));
        Assert.False(run.NotSure);
        Assert.Equal(DecidedBy.Judge, run.DecidedBy);
    }

    [Fact]
    public void A_verdict_above_the_line_reads_as_it_did()
    {
        using var scratch = new ScratchLedger();
        scratch.Record("2026-10-01", KeyConfidence.Medium, Detectors());

        var run = scratch.Latest();

        Assert.True(run.HasTaggableKey);
        Assert.False(run.Basis!.KeptTagged);
        Assert.Equal("detectors only", run.Basis.Word);
    }

    [Fact]
    public void A_verdict_seen_on_a_stem_stays_tagged_when_later_evidence_puts_it_below_the_line()
    {
        using var scratch = new ScratchLedger();
        scratch.Record("2026-12-10", KeyConfidence.Unknown, Detectors());
        var above = scratch.Latest();
        Assert.True(above.HasTaggableKey);

        Assert.Equal(1, scratch.Store.MarkTagged([Stem(above, "F# minor")]));
        Assert.Equal(0, scratch.Store.MarkTagged([Stem(above, "F# minor")]));

        scratch.Reread(Keydetect(0.9));

        var below = scratch.Latest();
        Assert.Equal(KeyConfidence.Medium, below.Confidence);
        Assert.True(below.HasTaggableKey);
        Assert.True(below.Basis!.KeptTagged);
    }

    [Fact]
    public void A_stem_already_carrying_the_key_keeps_a_verdict_that_recorded_a_tagging_grade()
    {
        using var scratch = new ScratchLedger();
        scratch.Record("2026-12-16", KeyConfidence.Medium, Keydetect(0.9));
        var parked = scratch.Latest();
        Assert.False(parked.HasTaggableKey);

        Assert.Equal(1, scratch.Store.MarkTagged([Stem(parked, "F# minor")]));

        Assert.True(scratch.Latest().HasTaggableKey);
    }

    [Fact]
    public void A_stem_carrying_another_key_marks_nothing()
    {
        using var scratch = new ScratchLedger();
        scratch.Record("2026-12-10", KeyConfidence.Unknown, Detectors());

        Assert.Equal(0, scratch.Store.MarkTagged([Stem(scratch.Latest(), "C major")]));
    }

    private static TaggedStem Stem(LedgerRun run, string applied) =>
        new()
        {
            Path = "a.flac",
            FileName = "a.flac",
            Root = "staging",
            SourceTrackKey = run.SourceTrackKey!,
            LedgerKey = run.Key,
            HasTaggableVerdict = run.HasTaggableKey,
            Confidence = run.Confidence,
            AppliedKey = applied,
        };

    private static string Keydetect(double r) =>
        new JsonObject
        {
            ["algorithms"] = new JsonObject
            {
                ["ffmpeg_keydetect"] = new JsonObject { ["key"] = "F# minor", ["r"] = r },
            },
        }.ToJsonString();

    private static string Detectors()
    {
        var algorithms = new JsonObject();

        foreach (var name in new[] { "ffmpeg_keydetect", "madmom", "essentia_edma" })
            algorithms[name] = new JsonObject
            {
                ["key"] = "F# minor",
                ["r"] = 0.9,
                ["confidence"] = 0.9,
            };

        return new JsonObject { ["algorithms"] = algorithms }.ToJsonString();
    }

    private sealed class ScratchLedger : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "crateside-tests",
            Guid.NewGuid().ToString("n")
        );

        public ScratchLedger() =>
            Store = new LedgerStore(Path.Combine(_folder, "ledger.db"), new FakeTimeProvider());

        public LedgerStore Store { get; }

        public void Record(string date, KeyConfidence grade, string evidence) =>
            Store.Record(
                new RunRecord
                {
                    RecordedAt = DateTimeOffset.Parse(date + "T00:00:00+00:00"),
                    Song = "a - b",
                    Artist = "A",
                    Title = "B",
                    SourceUrl = "https://music.youtube.com/watch?v=NSLYAT7sjAA",
                    Confidence = grade,
                    Center = new("F#", DiatonicMode.Aeolian),
                    Evidence = evidence,
                }
            );

        /// <summary>Changes what the run's detectors read, as a later reading or rule change does.</summary>
        public void Reread(string evidence)
        {
            Store.Save(context => context.Runs.Single().Evidence = evidence);
            Store.Invalidate();
        }

        public LedgerRun Latest()
        {
            Assert.True(Store.Read().TryGetLatestBySong("a - b", out var run));

            return run;
        }

        public void Dispose()
        {
            Store.Dispose();
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void The_real_ledger_gives_every_latest_verdict_a_basis_and_no_confidence_of_none()
    {
        Assert.SkipUnless(TestLedger.HasReal, "No ledger.db on this machine.");

        var ledger = TestLedger.FromReal();

        Assert.All(
            ledger.Latest,
            run =>
            {
                Assert.NotNull(run.Basis);
                Assert.NotEqual(KeyConfidence.Unknown, run.Confidence);
            }
        );
    }
}
