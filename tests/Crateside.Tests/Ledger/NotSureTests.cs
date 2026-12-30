using System.Text.Json.Nodes;
using Crateside.Core.Ableton;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;
using Crateside.Core.Tracks;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Ledger;

/// <summary>A key the user chose without being sure is graded by the rest of the basis and still releases the stems (ADR 0127).</summary>
public sealed class NotSureTests
{
    private static readonly MusicKey GMinor = MusicKey.FromString("G minor")!;
    private static readonly MusicKey ASharpMajor = MusicKey.FromString("A# major")!;
    private static readonly MusicKey CMinor = MusicKey.FromString("C minor")!;

    private const string Url = "https://music.youtube.com/watch?v=tqeWraoXsd0";

    private static BasisReadingInput Reading(string name, MusicKey? key, double confidence = 0.7) =>
        new(name, key, key is null ? null : confidence);

    /// <summary>Summer's windows: keydetect and the judge on G minor, madmom on A# major, Essentia on C minor.</summary>
    private static VerdictBasis Summer(
        bool notSure,
        BasisPageInput[]? pages = null,
        bool readAfterVerdict = false
    ) =>
        VerdictBasis.Derive(
            new(
                GMinor,
                false,
                DecidedBy.Person,
                [
                    Reading("keydetect", GMinor, 0.763),
                    Reading("madmom", ASharpMajor),
                    Reading("Essentia", CMinor),
                ],
                pages ?? [],
                false,
                "G minor",
                notSure,
                readAfterVerdict
            )
        );

    [Fact]
    public void A_sure_call_is_row_1_high_as_before()
    {
        var basis = Summer(notSure: false);

        Assert.Equal((1, KeyConfidence.High), (basis.Row, basis.Confidence));
        Assert.Equal("your call", basis.Word);
        Assert.Equal("your call, against 2 detectors (A# major, C minor)", basis.Line);
        Assert.False(basis.NotSure);
    }

    [Fact]
    public void A_not_sure_call_is_graded_by_the_rest_as_though_the_user_had_said_nothing()
    {
        var basis = Summer(notSure: true);

        Assert.Equal((13, KeyConfidence.Low), (basis.Row, basis.Confidence));
        Assert.True(basis.NotSure);
        Assert.True(basis.YourCall);
        Assert.Null(basis.YourEar);
        Assert.Equal("your call, not sure", basis.Word);
        Assert.Equal("your call, not sure, against 2 detectors (A# major, C minor)", basis.Line);
    }

    [Fact]
    public void Evidence_that_agrees_raises_a_not_sure_calls_confidence_and_nothing_else()
    {
        var basis = VerdictBasis.Derive(
            new(
                GMinor,
                false,
                DecidedBy.Person,
                [
                    Reading("keydetect", GMinor, 0.9),
                    Reading("madmom", GMinor),
                    Reading("Essentia", GMinor),
                ],
                [],
                false,
                null,
                NotSure: true
            )
        );

        Assert.Equal((9, KeyConfidence.Medium), (basis.Row, basis.Confidence));
        Assert.Equal("your call, not sure", basis.Line);
        Assert.Null(basis.NewEvidenceAgainst);
    }

    [Fact]
    public void A_not_sure_call_counts_a_page_that_agrees()
    {
        var basis = Summer(
            notSure: true,
            pages: [new("https://www.hooktheory.com/a", "Hooktheory", null, ["G minor"], 3, false)]
        );

        Assert.Equal((4, KeyConfidence.Medium), (basis.Row, basis.Confidence));
        Assert.Null(basis.NewEvidenceAgainst);
    }

    [Fact]
    public void A_page_a_later_lookup_found_that_names_another_key_is_new_evidence_against_a_not_sure_call()
    {
        var page = new BasisPageInput(
            "https://www.hooktheory.com/a",
            "Hooktheory",
            null,
            ["C minor"],
            3,
            false,
            Late: true
        );

        var notSure = Summer(notSure: true, pages: [page]);
        var seen = Summer(notSure: true, pages: [page with { Late = false }]);

        Assert.Equal(
            "Hooktheory states C minor, found after your call",
            notSure.NewEvidenceAgainst
        );
        Assert.Null(seen.NewEvidenceAgainst);
    }

    [Fact]
    public void Two_detectors_read_again_that_name_another_key_are_new_evidence_against_a_not_sure_call()
    {
        var basis = VerdictBasis.Derive(
            new(
                GMinor,
                false,
                DecidedBy.Person,
                [
                    Reading("keydetect", CMinor),
                    Reading("madmom", ASharpMajor),
                    Reading("Essentia", CMinor),
                ],
                [],
                false,
                null,
                NotSure: true,
                ReadAfterVerdict: true
            )
        );
        var unread = VerdictBasis.Derive(
            new(
                GMinor,
                false,
                DecidedBy.Person,
                [
                    Reading("keydetect", CMinor),
                    Reading("madmom", ASharpMajor),
                    Reading("Essentia", CMinor),
                ],
                [],
                false,
                null,
                NotSure: true
            )
        );

        Assert.Equal("keydetect and Essentia now read C minor", basis.NewEvidenceAgainst);
        Assert.Null(unread.NewEvidenceAgainst);
    }

    [Fact]
    public void A_sure_call_never_carries_new_evidence()
    {
        var basis = Summer(notSure: false, readAfterVerdict: true);

        Assert.Null(basis.NewEvidenceAgainst);
    }

    private static LedgerRun Run(
        DecidedBy by,
        KeyConfidence recorded,
        KeyConfidence calculated,
        string tonic = "G",
        DiatonicMode mode = DiatonicMode.Aeolian
    ) =>
        new()
        {
            Timestamp = DateTimeOffset.UnixEpoch,
            Song = "a - b",
            Center = new TonalCenter(tonic, mode),
            DecidedBy = by,
            RecordedConfidence = recorded,
            Confidence = calculated,
        };

    [Theory]
    [InlineData(DecidedBy.Person, KeyConfidence.Unknown, KeyConfidence.Low, true, true)]
    [InlineData(DecidedBy.Person, KeyConfidence.Unknown, KeyConfidence.High, true, true)]
    [InlineData(DecidedBy.Person, KeyConfidence.High, KeyConfidence.High, true, false)]
    [InlineData(DecidedBy.Judge, KeyConfidence.Unknown, KeyConfidence.Low, false, false)]
    [InlineData(DecidedBy.Judge, KeyConfidence.High, KeyConfidence.Medium, true, false)]
    [InlineData(DecidedBy.Rules, KeyConfidence.High, KeyConfidence.Low, false, false)]
    public void Any_call_of_the_users_is_taggable_and_only_a_not_sure_one_is_marked(
        DecidedBy by,
        KeyConfidence recorded,
        KeyConfidence calculated,
        bool taggable,
        bool notSure
    )
    {
        var run = Run(by, recorded, calculated);

        Assert.Equal(taggable, run.HasTaggableKey);
        Assert.Equal(notSure, run.NotSure);
    }

    [Theory]
    [InlineData(KeyConfidence.High)]
    [InlineData(KeyConfidence.Low)]
    public void A_not_sure_call_puts_every_stem_in_the_Key_caveat_Collection_whatever_its_grade(
        KeyConfidence calculated
    )
    {
        var notSure = Run(DecidedBy.Person, KeyConfidence.Unknown, calculated);
        var sure = Run(DecidedBy.Person, KeyConfidence.High, KeyConfidence.High);

        Assert.Contains(BrowserCollection.KeyCaveat, BrowserCollections.TrackMarksFor(notSure));
        Assert.DoesNotContain(BrowserCollection.KeyCaveat, BrowserCollections.TrackMarksFor(sure));
    }

    [Fact]
    public void Going_back_to_sure_takes_the_caveat_away_unless_another_reason_keeps_it()
    {
        var modal = Run(
            DecidedBy.Person,
            KeyConfidence.High,
            KeyConfidence.High,
            "D",
            DiatonicMode.Dorian
        );

        Assert.Contains(BrowserCollection.KeyCaveat, BrowserCollections.TrackMarksFor(modal));
    }

    private static string Evidence(string keydetect, string madmom, string essentia) =>
        new JsonObject
        {
            ["algorithms"] = new JsonObject
            {
                ["ffmpeg_keydetect"] = new JsonObject { ["key"] = keydetect, ["r"] = 0.763 },
                ["madmom"] = new JsonObject { ["key"] = madmom, ["confidence"] = 0.7 },
                ["essentia_edma"] = new JsonObject { ["key"] = essentia, ["confidence"] = 0.6 },
            },
        }.ToJsonString();

    private static RunRecord Call(DateTimeOffset at, string tonic, KeyConfidence confidence) =>
        new()
        {
            RecordedAt = at,
            Song = "seven lions - summer",
            Artist = "Seven Lions",
            Title = "Summer",
            SourceUrl = Url,
            DecidedBy = DecidedBy.Person,
            Confidence = confidence,
            Center = new(tonic, DiatonicMode.Aeolian),
            Sources =
            [
                new RunSource
                {
                    Kind = SourceKind.Ear,
                    States = $"{tonic} minor",
                    StatesKey = $"{tonic} minor",
                },
            ],
            Evidence = Evidence("G minor", "A# major", "C minor"),
        };

    [Fact]
    public void The_ledger_records_a_not_sure_run_as_Unknown_and_the_latest_run_wins()
    {
        using var store = new LedgerStore(LedgerStore.InMemory, new FakeTimeProvider());
        var start = DateTimeOffset.Parse("2026-12-15T10:00:00+00:00");

        Assert.IsType<RecordOutcome.Recorded>(
            store.Record(Call(start, "G", KeyConfidence.Unknown))
        );

        Assert.True(store.Read().TryGetLatestByTrackKey("tqeWraoXsd0", out var notSure));
        Assert.Equal(KeyConfidence.Unknown, notSure.RecordedConfidence);
        Assert.Equal(KeyConfidence.Low, notSure.Confidence);
        Assert.True(notSure.NotSure);
        Assert.True(notSure.HasTaggableKey);
        Assert.Equal("G minor", notSure.Key);
        Assert.Equal(
            "your call, not sure, against 2 detectors (A# major, C minor)",
            notSure.Basis!.Line
        );

        store.Record(Call(start.AddMinutes(1), "G", KeyConfidence.High));

        Assert.True(store.Read().TryGetLatestByTrackKey("tqeWraoXsd0", out var sure));
        Assert.False(sure.NotSure);
        Assert.Equal(KeyConfidence.High, sure.Confidence);
        Assert.Equal("your call, against 2 detectors (A# major, C minor)", sure.Basis!.Line);

        store.Record(Call(start.AddMinutes(2), "C", KeyConfidence.Unknown));

        Assert.True(store.Read().TryGetLatestByTrackKey("tqeWraoXsd0", out var changed));
        Assert.Equal("C minor", changed.Key);
        Assert.True(changed.NotSure);
        Assert.Equal(3, store.Read().Runs.Count);
    }

    private static TrackRow Row(LedgerRun verdict) =>
        new()
        {
            TrackKey = "tqeWraoXsd0",
            PlaylistItemId = "PLI-a",
            Title = "Seven Lions - Summer",
            Verdict = verdict,
        };

    [Fact]
    public void A_not_sure_call_is_in_the_not_sure_filter_and_needs_attention_only_on_new_evidence()
    {
        var plain = Row(
            Run(DecidedBy.Person, KeyConfidence.Unknown, KeyConfidence.Low) with
            {
                Basis = Summer(notSure: true),
            }
        );
        var against = Row(
            Run(DecidedBy.Person, KeyConfidence.Unknown, KeyConfidence.Low) with
            {
                Basis = Summer(
                    notSure: true,
                    pages:
                    [
                        new(
                            "https://www.hooktheory.com/a",
                            "Hooktheory",
                            null,
                            ["C minor"],
                            3,
                            false,
                            Late: true
                        ),
                    ]
                ),
            }
        );
        var sure = Row(
            Run(DecidedBy.Person, KeyConfidence.High, KeyConfidence.High) with
            {
                Basis = Summer(notSure: false),
            }
        );

        Assert.True(plain.Matches(TrackFilter.NotSure));
        Assert.False(plain.Matches(TrackFilter.NeedsAttention));
        Assert.True(against.Matches(TrackFilter.NotSure));
        Assert.True(against.Matches(TrackFilter.NeedsAttention));
        Assert.False(sure.Matches(TrackFilter.NotSure));
        Assert.False(sure.Matches(TrackFilter.NeedsAttention));
        Assert.Equal("your call, not sure", plain.BasisWord);
        Assert.Equal("Hooktheory states C minor, found after your call", against.NotSureEvidence);
        Assert.Contains("New evidence: Hooktheory states C minor", against.Detail);
    }

    /// <summary>What the gate and the Key caveat were before sureness existed.</summary>
    private static void AssertAsBefore(IEnumerable<LedgerRun> runs)
    {
        foreach (var run in runs)
        {
            var taggable =
                run.Key is not null && run.Confidence is KeyConfidence.High or KeyConfidence.Medium;
            var caveat =
                run.IsCollapsed
                || run.Confidence is KeyConfidence.Low or KeyConfidence.Withheld
                || run.Sections.Any(section => section.IsConfirmed)
                || run.Basis?.ReadsNotSure is true;

            Assert.False(run.NotSure, run.Song);
            Assert.Equal(taggable, run.HasTaggableKey);
            Assert.Equal(
                caveat,
                BrowserCollections.TrackMarksFor(run).Contains(BrowserCollection.KeyCaveat)
            );
            Assert.Null(run.Basis?.NewEvidenceAgainst);
            // A verdict kept tagged below the line reads as not sure with no call behind it.
            if (run.Basis?.KeptTagged != true)
                Assert.DoesNotContain("not sure", run.Basis?.Line ?? string.Empty);
        }
    }

    [Fact]
    public void With_no_not_sure_call_every_gate_tag_and_Collection_is_as_it_was()
    {
        using var store = new LedgerStore(LedgerStore.InMemory, new FakeTimeProvider());
        var at = DateTimeOffset.Parse("2026-12-10T10:00:00+00:00");
        (DecidedBy By, KeyConfidence Recorded, string? Tonic)[] shape =
        [
            (DecidedBy.Judge, KeyConfidence.High, "G"),
            (DecidedBy.Judge, KeyConfidence.Medium, "C"),
            (DecidedBy.Judge, KeyConfidence.Low, "D"),
            (DecidedBy.Judge, KeyConfidence.Unknown, "A"),
            (DecidedBy.Judge, KeyConfidence.Withheld, null),
            (DecidedBy.Rules, KeyConfidence.High, "E"),
            (DecidedBy.Rules, KeyConfidence.Medium, "F"),
            (DecidedBy.Person, KeyConfidence.High, "B"),
        ];

        foreach (
            var (by, recorded, tonic, index) in shape.Select(
                (row, index) => (row.By, row.Recorded, row.Tonic, index)
            )
        )
        {
            store.Record(
                new RunRecord
                {
                    RecordedAt = at.AddMinutes(index),
                    Song = $"artist - song {index}",
                    Artist = "Artist",
                    Title = $"Song {index}",
                    SourceUrl = $"https://music.youtube.com/watch?v=aaaaaaaaa{index:00}",
                    DecidedBy = by,
                    Confidence = recorded,
                    Center = tonic is null ? null : new(tonic, DiatonicMode.Aeolian),
                    Evidence = Evidence(
                        $"{tonic ?? "C"} minor",
                        "A# major",
                        $"{tonic ?? "C"} minor"
                    ),
                }
            );
        }

        var runs = store.Read().Runs;

        Assert.Equal(shape.Length, runs.Count);
        AssertAsBefore(runs);
    }

    [Fact]
    public void On_the_real_ledger_with_no_not_sure_call_every_gate_tag_and_Collection_is_as_it_was()
    {
        Assert.SkipUnless(TestLedger.HasReal, "No ledger.db on this machine.");

        var runs = TestLedger.FromReal().Runs;

        Assert.SkipWhen(runs.Any(run => run.NotSure), "The real ledger holds a not-sure call.");
        AssertAsBefore(runs);
    }
}
