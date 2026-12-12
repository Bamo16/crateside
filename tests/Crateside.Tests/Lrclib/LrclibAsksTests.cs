using System.Text.Json;
using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Lrclib;
using Crateside.Core.Orchestration;
using Crateside.Core.Plans;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Lrclib;

public sealed class LrclibAsksTests : IDisposable
{
    private const string Strobe = "aaaaaaaaaaa";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();

    private readonly WorkingSet _workingSet;

    public LrclibAsksTests() =>
        _workingSet = new WorkingSet(new CratesidePaths { DataRoot = _directory });

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);

        GC.SuppressFinalize(this);
    }

    private KeyLedger Judged(string trackKey, string artist = "deadmau5", string title = "Strobe")
    {
        var path = Path.Combine(_directory, "runs.jsonl");

        Directory.CreateDirectory(_directory);
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(
                new
                {
                    timestamp = "2026-08-16T00:00:00+00:00",
                    song = $"{artist} - {title}".ToLowerInvariant(),
                    artist,
                    title,
                    source_url = $"https://music.youtube.com/watch?v={trackKey}",
                    verdict = new { key = "C major", confidence = "HIGH" },
                }
            )
        );

        return TestLedger.From(path);
    }

    private void Downloaded(string trackKey) =>
        File.WriteAllText(Path.Combine(_workingSet.Prepare(trackKey), "source.m4a"), "audio");

    private IReadOnlyList<LrclibAsk> Owed(
        KeyLedger ledger,
        StemPlan? plan = null,
        LrclibStore? store = null
    ) =>
        new LrclibAsks(store ?? new LrclibStore(_ledger), _workingSet).Owed(
            [new WorkItem { TrackKey = Strobe, Title = "Strobe" }],
            plan is null
                ? new Dictionary<string, TrackInstruction>()
                : new()
                {
                    [Strobe] = new TrackInstruction { TrackKey = Strobe, Plan = plan },
                },
            ledger
        );

    [Fact]
    public void A_named_downloaded_track_with_no_plan_said_is_owed_an_ask()
    {
        Downloaded(Strobe);

        var ask = Assert.Single(Owed(Judged(Strobe)));

        Assert.Equal(("deadmau5", "Strobe"), (ask.Artist, ask.Title));
        Assert.EndsWith("source.m4a", ask.SourcePath);
    }

    [Fact]
    public void A_track_whose_plan_was_said_is_not_asked_about()
    {
        Downloaded(Strobe);

        Assert.Empty(Owed(Judged(Strobe), StemPlan.InstrumentalRelease));
    }

    [Fact]
    public void A_track_with_no_judged_name_or_no_audio_is_never_held()
    {
        Downloaded(Strobe);

        Assert.Empty(Owed(TestLedger.From("does-not-exist")));
        Assert.Empty(
            new LrclibAsks(new LrclibStore(_ledger), _workingSet).Owed(
                [new WorkItem { TrackKey = "bbbbbbbbbbb", Title = "Other" }],
                new Dictionary<string, TrackInstruction>(),
                Judged("bbbbbbbbbbb")
            )
        );
    }

    [Fact]
    public void An_answer_settles_it_and_three_unanswered_tries_settle_it_too()
    {
        Downloaded(Strobe);

        var ledger = Judged(Strobe);
        var store = new LrclibStore(_ledger);
        var at = new FakeTimeProvider().GetUtcNow();

        store.Record(Strobe, LrclibAnswer.NoAnswer, at);
        store.Record(Strobe, LrclibAnswer.NoAnswer, at);

        Assert.Single(Owed(ledger, store: store));

        store.Record(Strobe, LrclibAnswer.NoAnswer, at);

        Assert.Empty(Owed(ledger, store: store));
        Assert.Equal(3, new LrclibStore(_ledger).Read()[Strobe].Attempts);
    }
}
