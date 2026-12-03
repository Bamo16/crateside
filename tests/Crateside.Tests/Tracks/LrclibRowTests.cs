using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Plans;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;

namespace Crateside.Tests.Tracks;

public sealed class LrclibRowTests : IDisposable
{
    private const string Track = "aaaaaaaaaaa";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    public LrclibRowTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    private TrackRow RowWith(StemPlan? plan, bool setByLrclib, bool awaiting = false)
    {
        var instructions = new Dictionary<string, TrackInstruction>
        {
            [Track] = new() { TrackKey = Track, Plan = plan },
        };
        var view = WorkListsView.Compose(
            [new WorkItem { TrackKey = Track, Title = "deadmau5 - Strobe" }],
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            instructions,
            awaitingLookup: awaiting ? new HashSet<string> { Track } : null
        );

        var path = Path.Combine(_root, "runs.jsonl");

        File.WriteAllText(path, string.Empty);

        return Assert.Single(
            TracksView
                .Compose(
                    view,
                    TestLedger.From(path),
                    [],
                    new Dictionary<string, IReadOnlyList<StemOnDisk>>(),
                    _root,
                    new JobStore(Path.Combine(_root, "jobs.jsonl")),
                    instructions,
                    annotations: new TrackAnnotations
                    {
                        LrclibInstrumental = setByLrclib ? new HashSet<string> { Track } : [],
                    }
                )
                .Rows
        );
    }

    [Fact]
    public void A_track_lrclib_set_to_instrumental_says_so_with_its_reason()
    {
        var row = RowWith(StemPlan.InstrumentalRelease, setByLrclib: true);

        Assert.True(row.ListedInstrumental);
        Assert.Contains(RowFlags.Of(row), flag => flag.Words == "LRCLIB: instrumental");
    }

    [Fact]
    public void The_flag_goes_once_the_plan_is_anything_else()
    {
        Assert.False(RowWith(StemPlan.Default, setByLrclib: true).ListedInstrumental);
    }

    [Fact]
    public void An_instrumental_plan_lrclib_did_not_set_carries_no_flag()
    {
        Assert.False(RowWith(StemPlan.InstrumentalRelease, setByLrclib: false).ListedInstrumental);
    }

    [Fact]
    public void A_track_separation_waits_on_says_it_is_asking_lrclib()
    {
        var row = RowWith(null, setByLrclib: false, awaiting: true);

        Assert.True(row.AwaitingLrclib);
        Assert.Contains(RowFlags.Of(row), flag => flag.Words == "asking LRCLIB");
    }
}
