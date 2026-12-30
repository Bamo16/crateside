using System.Text.Json;
using Crateside.Core.Audit;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Ledger;

/// <summary>
/// The three verdicts #269 was found on: what each was recorded on and its detectors' keys as the ledger
/// holds them, and the pages as Hooktheory served them on 2026-12-28.
/// </summary>
public sealed class PageChangeTests : IDisposable
{
    private const string ReadyToGo = "qp8fzSh1cRs";
    private const string Caramelldansen = "UwTt2Ox_0AE";
    private const string Lollipop = "D-GVWI2_XOA";

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );
    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero)
    );
    private readonly LedgerStore _ledger;
    private readonly PageChecks _checks;

    public PageChangeTests()
    {
        _ledger = new LedgerStore(Path.Combine(_folder, "ledger.db"), _clock);
        _checks = new PageChecks(
            _ledger,
            new SourcePages(new FixedHttpClientFactory(new HttpClient(new Fixtures())), _clock),
            _clock,
            () => { }
        );

        Record(
            ReadyToGo,
            "2026-08-10",
            new("D", DiatonicMode.Ionian),
            "republica/ready-to-go",
            "D major",
            DiatonicMode.Mixolydian,
            ("D major", 0.795),
            ("D minor", 0.653),
            ("D minor", 0.928)
        );
        Record(
            Caramelldansen,
            "2026-09-27",
            new("F#", DiatonicMode.Ionian),
            "caramell/caramelldansen",
            "F# major",
            null,
            ("F# major", 0.848),
            ("F# major", 0.995),
            ("F# major", 0.948)
        );
        Record(
            Lollipop,
            "2026-09-11",
            new("D", DiatonicMode.Aeolian),
            "lil-wayne/lollipop",
            "D minor",
            null,
            ("D minor", 0.863),
            ("D minor", 0.832),
            ("D minor", 0.859)
        );
    }

    [Fact]
    public async Task The_first_pass_flags_all_three_and_grades_two_down()
    {
        Assert.False(Basis(ReadyToGo).PageChanged);
        Assert.Equal(
            (4, 3, 3),
            (Basis(ReadyToGo).Row, Basis(Caramelldansen).Row, Basis(Lollipop).Row)
        );

        await Pass();

        Assert.All(
            [ReadyToGo, Caramelldansen, Lollipop],
            track => Assert.True(Basis(track).PageChanged)
        );
        Assert.Equal(
            (8, 7, 3),
            (Basis(ReadyToGo).Row, Basis(Caramelldansen).Row, Basis(Lollipop).Row)
        );
        Assert.Equal(
            ["2 steps", "3+ steps", "mode"],
            new[] { ReadyToGo, Caramelldansen, Lollipop }.Select(track => Change(track).Kind)
        );
        Assert.Equal(
            new SectionChange("Chorus", "D minor", "D dorian"),
            Assert.Single(Change(Lollipop).Sections)
        );
        Assert.Equal("saverofthewo", Change(ReadyToGo).Editor);
        Assert.EndsWith("Hooktheory changed since the verdict", Basis(Lollipop).Line);

        // Tagged before the change, so it keeps its grade and reads as not sure.
        Assert.True(Basis(ReadyToGo).KeptTagged);
        Assert.Equal(KeyConfidence.High, Basis(ReadyToGo).Confidence);
    }

    [Fact]
    public async Task Why_this_key_spells_a_stated_key_as_the_page_does()
    {
        await Pass();

        var lines = Crateside.Components.KeyText.BasisReadings(Basis(Caramelldansen));

        Assert.Contains(lines, line => line.EndsWith("states Eb major", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("D♯ maj", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Seen_clears_the_flag_and_a_later_change_raises_it_again()
    {
        await Pass();
        _ledger.MarkSeen(Lollipop, Url("lil-wayne/lollipop"), _clock.GetUtcNow());

        Assert.False(Basis(Lollipop).PageChanged);

        _clock.Advance(TimeSpan.FromDays(31));
        Read("lil-wayne/lollipop", "F major");

        Assert.True(Basis(Lollipop).PageChanged);
    }

    [Fact]
    public async Task A_page_that_goes_back_to_the_baseline_clears_the_flag()
    {
        await Pass();
        _ledger.MarkSeen(Lollipop, Url("lil-wayne/lollipop"), _clock.GetUtcNow());
        _clock.Advance(TimeSpan.FromDays(31));
        Read("lil-wayne/lollipop", "F major");
        _clock.Advance(TimeSpan.FromDays(31));
        Read("lil-wayne/lollipop", "D minor", "D dorian");

        Assert.False(Basis(Lollipop).PageChanged);
    }

    [Fact]
    public async Task A_new_run_after_the_reading_clears_the_flag()
    {
        await Pass();
        _clock.Advance(TimeSpan.FromDays(1));
        Record(
            ReadyToGo,
            "2027-01-02",
            new("D", DiatonicMode.Aeolian),
            "republica/ready-to-go",
            "D minor",
            null,
            ("D major", 0.795),
            ("D minor", 0.653),
            ("D minor", 0.928)
        );

        Assert.False(Basis(ReadyToGo).PageChanged);
    }

    [Fact]
    public async Task A_confirmed_speed_up_makes_the_original_agree_and_clears_the_flag()
    {
        await Pass();
        _ledger.Relate(
            Caramelldansen,
            Url("caramell/caramelldansen"),
            RecordingRelation.SpeedUp,
            3,
            _clock.GetUtcNow()
        );

        var basis = Basis(Caramelldansen);
        var page = Assert.Single(basis.Pages);

        Assert.Equal(
            (PageStance.Agrees, 3, KeyConfidence.High),
            (page.Stance, basis.Row, basis.Confidence)
        );
        Assert.Equal(new PageRelation(RecordingRelation.SpeedUp, 3, true), page.Related);
        Assert.False(basis.PageChanged);
        Assert.False(basis.KeptTagged);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_unconfirmed_proposal_does_not_count(bool fromTheJudgesField)
    {
        const string track = "ER8z-iLK91Y";

        _ledger.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse(
                    fromTheJudgesField ? "2027-01-05T12:00:00Z" : "2026-08-29T12:00:00Z"
                ),
                Song = track,
                Artist = "Paul Russell",
                SourceUrl = $"https://music.youtube.com/watch?v={track}",
                Confidence = KeyConfidence.Unknown,
                Center = new("C", DiatonicMode.Ionian),
                Sources =
                [
                    new RunSource
                    {
                        Url = Url("the-emotions/best-of-my-love"),
                        Kind = SourceKind.Authoritative,
                        StatesKey = "C major",
                        States = "the interpolated source, in C major",
                        Relation = fromTheJudgesField ? RecordingRelation.Interpolation : null,
                    },
                ],
            }
        );

        var basis = Basis(track);
        var page = Assert.Single(basis.Pages);

        Assert.False(page.IsCounted);
        Assert.Equal(new PageRelation(RecordingRelation.Interpolation, 0, false), page.Related);
        Assert.Empty(basis.CountedPages);
    }

    [Fact]
    public void A_proposal_said_to_be_the_tracks_own_counts_through_a_new_reading_and_a_new_run()
    {
        const string track = "ownRecord11";
        ProposedByTheJudge(track, "2027-01-05T12:00:00Z");

        _clock.SetUtcNow(DateTimeOffset.Parse("2027-01-06T12:00:00Z"));
        _ledger.Relate(track, Url("the-emotions/best-of-my-love"), null, 0, _clock.GetUtcNow());

        AssertOwn(Basis(track), PageStance.Agrees);

        _clock.Advance(TimeSpan.FromDays(31));
        Read("the-emotions/best-of-my-love", "D major");

        AssertOwn(Basis(track), PageStance.StatesAnother);
        Assert.True(Basis(track).PageChanged);

        ProposedByTheJudge(track, "2027-03-01T12:00:00Z");

        AssertOwn(Basis(track), PageStance.StatesAnother);

        _ledger.Unrelate(track, Url("the-emotions/best-of-my-love"), _clock.GetUtcNow());

        var page = Assert.Single(Basis(track).Pages);

        Assert.Equal((false, false), (page.IsCounted, page.OwnRecording));
    }

    [Fact]
    public void A_tagged_verdict_stays_tagged_when_its_own_page_counts_against_it()
    {
        const string track = "ownTagged11";
        ProposedByTheJudge(track, "2027-01-05T12:00:00Z", KeyConfidence.High, stated: "D major");

        Assert.Equal(
            1,
            _ledger.MarkTagged([
                new TaggedStem
                {
                    Path = "a.flac",
                    FileName = "a.flac",
                    Root = "Staging",
                    SourceTrackKey = track,
                    AppliedKey = "C major",
                },
            ])
        );

        _ledger.Relate(track, Url("the-emotions/best-of-my-love"), null, 0, _clock.GetUtcNow());

        var basis = Basis(track);

        Assert.Equal((true, KeyConfidence.High), (basis.KeptTagged, basis.Confidence));
    }

    [Fact]
    public void A_reading_of_the_page_as_it_stood_at_the_verdict_is_the_baseline()
    {
        const string track = "stoodAt1111";
        ProposedCited(track);

        // Read after the verdict, last edited before it; then edited again for chords only.
        ReadEdited("2026-08-01", ("Verse", "C minor"), ("Bridge", "C dorian"));
        _clock.Advance(TimeSpan.FromDays(31));
        ReadEdited("2027-01-15", ("Verse", "C minor"), ("Bridge", "C dorian"));

        Assert.False(Basis(track).PageChanged);

        _clock.Advance(TimeSpan.FromDays(31));
        ReadEdited("2027-02-15", ("Verse", "C minor"), ("Bridge", "Eb major"));

        Assert.Equal(
            new SectionChange("Bridge", "C dorian", "Eb major"),
            Assert.Single(Change(track).Sections)
        );
    }

    [Fact]
    public void A_section_new_to_the_page_has_no_old_key()
    {
        const string track = "newSection1";
        ProposedCited(track);
        ReadEdited("2026-08-01", ("Verse", "C minor"), ("Bridge", "Ab major"));
        _clock.Advance(TimeSpan.FromDays(31));
        ReadEdited(
            "2027-01-15",
            ("Intro", "F# major"),
            ("Verse", "C minor"),
            ("Bridge", "Ab major")
        );

        Assert.Equal(
            new SectionChange("Intro", null, "F# major"),
            Assert.Single(Change(track).Sections)
        );
    }

    private void ProposedCited(string track) =>
        _ledger.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse("2026-09-01T00:00:00Z"),
                Song = track,
                SourceUrl = $"https://music.youtube.com/watch?v={track}",
                Confidence = KeyConfidence.High,
                Center = new("C", DiatonicMode.Aeolian),
                Sources =
                [
                    new RunSource
                    {
                        Url = Url("a/b"),
                        Kind = SourceKind.Authoritative,
                        StatesKey = "C minor",
                    },
                ],
            }
        );

    private void ReadEdited(string edited, params (string Section, string Key)[] keys) =>
        _ledger.AddPageReading(
            VerdictBasisReader.Normal(Url("a/b")),
            new FetchedPage
            {
                Site = "Hooktheory",
                Url = Url("a/b"),
                Keys = [.. keys.Select(key => new PageKey(key.Key, key.Section, null))],
                Tab = new HooktheoryTab
                {
                    LastEdited = DateTimeOffset.Parse(edited + "T00:00:00Z"),
                },
                ReadAt = _clock.GetUtcNow(),
            },
            _clock.GetUtcNow()
        );

    private void AssertOwn(VerdictBasis basis, PageStance stance)
    {
        var page = Assert.Single(basis.Pages);

        Assert.Equal((true, true, stance), (page.IsCounted, page.OwnRecording, page.Stance));
        Assert.Null(page.Related);
    }

    private void ProposedByTheJudge(
        string track,
        string at,
        KeyConfidence confidence = KeyConfidence.Unknown,
        string stated = "C major"
    ) =>
        _ledger.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse(at),
                Song = track,
                SourceUrl = $"https://music.youtube.com/watch?v={track}",
                Confidence = confidence,
                Center = new("C", DiatonicMode.Ionian),
                Sources =
                [
                    new RunSource
                    {
                        Url = Url("the-emotions/best-of-my-love"),
                        Kind = SourceKind.Authoritative,
                        StatesKey = stated,
                        Relation = RecordingRelation.Interpolation,
                    },
                ],
            }
        );

    [Theory]
    [InlineData("F harmonicMinor")]
    [InlineData("Scoring")]
    public void A_newest_reading_with_a_scale_or_no_key_leaves_the_page_counting(string written)
    {
        const string track = "harmonicGds";

        _ledger.Record(
            new RunRecord
            {
                RecordedAt = _clock.GetUtcNow(),
                Song = track,
                SourceUrl = $"https://music.youtube.com/watch?v={track}",
                Confidence = KeyConfidence.High,
                Center = new("F", DiatonicMode.Aeolian),
                Sources =
                [
                    new RunSource
                    {
                        Url = Url("ciara/goodies"),
                        Kind = SourceKind.Authoritative,
                        StatesKey = "F minor",
                    },
                ],
            }
        );
        Read("ciara/goodies", written);

        var page = Assert.Single(Basis(track).Pages);

        Assert.Equal((true, PageStance.Agrees), (page.IsCounted, page.Stance));
        Assert.False(Basis(track).PageChanged);
    }

    [Fact]
    public void A_page_unchanged_since_the_run_read_it_counts_as_it_did()
    {
        const string track = "unchanged11";
        var page = new FetchedPage
        {
            Site = "Hooktheory",
            Url = Url("korn/freak-on-a-leash"),
            Keys = [new("D phrygianDominant", "Verse", null), new("A major", "Bridge", null)],
        };

        _ledger.Record(
            new RunRecord
            {
                RecordedAt = _clock.GetUtcNow(),
                Song = track,
                SourceUrl = $"https://music.youtube.com/watch?v={track}",
                Confidence = KeyConfidence.High,
                Center = new("D", DiatonicMode.Ionian),
                Sources =
                [
                    new RunSource
                    {
                        Url = page.Url,
                        Kind = SourceKind.Authoritative,
                        StatesKey = "D minor",
                        StatesMode = DiatonicMode.Phrygian,
                    },
                ],
                Lookups = JsonSerializer.Serialize<IReadOnlyList<SiteLookup>>(
                    [new("Hooktheory", LookupStatus.Found, [page])],
                    SiteLookupJsonContext.Default.IReadOnlyListSiteLookup
                ),
            }
        );

        Assert.Equal(PageStance.StatesAnother, Assert.Single(Basis(track).Pages).Stance);
    }

    private Task Pass() => _checks.CheckAsync(_checks.Due(), TestContext.Current.CancellationToken);

    private VerdictBasis Basis(string track)
    {
        Assert.True(_ledger.Read().TryGetLatestByTrackKey(track, out var run));

        return run.Basis!;
    }

    private PageChange Change(string track) =>
        Assert.Single(Basis(track).Pages, page => page.Change is not null).Change!;

    private static string Url(string page) => $"https://www.hooktheory.com/theorytab/view/{page}";

    private void Read(string page, params string[] keys) =>
        _ledger.AddPageReading(
            VerdictBasisReader.Normal(Url(page)),
            new FetchedPage
            {
                Site = "Hooktheory",
                Url = Url(page),
                Keys = [.. keys.Select((key, index) => new PageKey(key, $"Part {index}", null))],
                ReadAt = _clock.GetUtcNow(),
            },
            _clock.GetUtcNow()
        );

    private void Record(
        string track,
        string date,
        TonalCenter center,
        string page,
        string states,
        DiatonicMode? mode,
        (string Key, double Confidence) keydetect,
        (string Key, double Confidence) madmom,
        (string Key, double Confidence) essentia
    ) =>
        _ledger.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse(date + "T12:00:00+00:00"),
                Song = track,
                SourceUrl = $"https://music.youtube.com/watch?v={track}",
                Confidence = KeyConfidence.High,
                Center = center,
                Sources =
                [
                    new RunSource
                    {
                        Url = Url(page),
                        Kind = SourceKind.Authoritative,
                        StatesKey = states,
                        StatesMode = mode,
                    },
                ],
                Evidence = JsonSerializer.Serialize(
                    new
                    {
                        algorithms = new
                        {
                            ffmpeg_keydetect = new
                            {
                                key = keydetect.Key,
                                r = keydetect.Confidence,
                            },
                            madmom = new { key = madmom.Key, confidence = madmom.Confidence },
                            essentia_edma = new
                            {
                                key = essentia.Key,
                                confidence = essentia.Confidence,
                            },
                        },
                    }
                ),
            }
        );

    public void Dispose()
    {
        _checks.Dispose();
        _ledger.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private sealed class Fixtures : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var body = request.RequestUri!.Host is "api.hooktheory.com"
                ? "{}"
                : File.ReadAllText(
                    Path.Combine(
                        AppContext.BaseDirectory,
                        "Fixtures",
                        "SourcePages",
                        $"hooktheory-{request.RequestUri.Segments[^1]}.html"
                    )
                );

            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
        }
    }
}
