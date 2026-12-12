using Crateside.Components;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Plans;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Crateside.Tests.Tracks;

namespace Crateside.Tests.Components;

/// <summary>Separate in full on an unseparated track LRCLIB listed as instrumental (#184, ADR 0117).</summary>
public sealed class SeparateInFullTests : IDisposable
{
    private const string Track = "aaaaaaaaaaa";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly List<IDisposable> _disposables = [];

    public SeparateInFullTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (var disposable in _disposables)
            disposable.Dispose();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Pressing_it_clears_the_flag_and_the_plan_shows_the_usual_stems()
    {
        var ledger = new LedgerStore(LedgerStore.InMemory, TimeProvider.System);
        var instructions = new TrackInstructionStore(ledger);
        var signals = new StageSignals(new DrainControl(), new VerdictControl());
        using var tracks = new TracksService(
            new TracksReads(() => new TracksView { Rows = [Compose(instructions)] }),
            new StageHub()
        );
        var editor = new StemEditor(
            instructions,
            null!,
            null!,
            null!,
            signals,
            tracks,
            null!,
            new ActionLog(Path.Combine(_root, "actions.jsonl")),
            null!
        );

        _disposables.AddRange([ledger, signals]);

        instructions.SetPlan(Track, StemPlan.InstrumentalRelease);

        var before = Compose(instructions);

        Assert.True(before.ListedInstrumental);
        Assert.Contains(RowFlags.Of(before), flag => flag.Words == "LRCLIB: instrumental");
        Assert.Equal(StemPlan.InstrumentalRelease, before.Plan);
        Assert.True(before.CanChangePlan);

        await editor.SeparateInFullAsync(before);

        var after = Compose(instructions);

        Assert.Null(editor.Problem);
        Assert.False(after.ListedInstrumental);
        Assert.DoesNotContain(RowFlags.Of(after), flag => flag.Words == "LRCLIB: instrumental");
        Assert.Equal(StemPlan.Default, after.Plan);
        Assert.NotEmpty(after.Plan.Presets);
    }

    private TrackRow Compose(TrackInstructionStore instructions)
    {
        var byKey = instructions.Read().ToDictionary(instruction => instruction.TrackKey);
        var view = WorkListsView.Compose(
            [new WorkItem { TrackKey = Track, Title = "deadmau5 - Strobe" }],
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            byKey
        );
        var runs = Path.Combine(_root, "runs.jsonl");

        File.WriteAllText(runs, string.Empty);

        return Assert.Single(
            TracksView
                .Compose(
                    view,
                    TestLedger.From(runs),
                    [],
                    new Dictionary<string, IReadOnlyList<StemOnDisk>>(),
                    _root,
                    new JobStore(Path.Combine(_root, "jobs.jsonl")),
                    byKey,
                    annotations: new TrackAnnotations
                    {
                        LrclibInstrumental = new HashSet<string> { Track },
                    }
                )
                .Rows
        );
    }
}
