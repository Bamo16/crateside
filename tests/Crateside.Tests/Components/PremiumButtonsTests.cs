using System.Runtime.CompilerServices;
using Crateside.Api;
using Crateside.Components;
using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Crateside.Tests.Tracks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crateside.Tests.Components;

/// <summary><em>Use it anyway</em> on a parked upload and beside a refused re-judge (ADR 0128).</summary>
public sealed class PremiumButtonsTests : IDisposable
{
    private const string Track = "aaaaaaaaaaa";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();
    private readonly TrackInstructionStore _instructions;
    private readonly WorkingSet _set;
    private readonly JobStore _jobs;
    private readonly StageSignals _signals = new(new DrainControl(), new VerdictControl());

    public PremiumButtonsTests()
    {
        Directory.CreateDirectory(_root);
        _instructions = new(_ledger);
        _set = new(Path.Combine(_root, "working"));
        _jobs = new(Path.Combine(_root, "jobs.jsonl"));
    }

    public void Dispose()
    {
        _signals.Dispose();
        _ledger.Dispose();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task On_a_parked_upload_it_accepts_the_upload_and_what_was_recorded()
    {
        var refused = new Acquisition
        {
            PremiumStatus = PremiumStatus.SourceHasNoPremiumAudio,
            NothingFetched = true,
        };
        _set.Prepare(Track);
        _set.SaveAcquisition(Track, refused);

        await PressAsync(
            new TrackRow
            {
                TrackKey = Track,
                Title = "A Song",
                ParkedFor = ParkReason.PremiumShortfall,
                Acquisition = refused,
            }
        );

        Assert.Equal(Track, Assert.Single(_instructions.Read()).AcceptedUpload);
        Assert.True(_set.AcquisitionFor(Track)!.IsAccepted);
    }

    [Fact]
    public async Task Beside_a_refused_rejudge_it_accepts_the_upload_and_forgives_the_judging()
    {
        _jobs.Record(Track, JobStage.Verdict, JobStatus.Failed, error: VerdictResult.MixRefused);

        await PressAsync(
            new TrackRow
            {
                TrackKey = Track,
                Title = "A Song",
                Retrying = new StageFailure(JobStage.Verdict, 1, VerdictResult.MixRefused),
            }
        );

        Assert.Equal(Track, Assert.Single(_instructions.Read()).AcceptedUpload);
        Assert.True(_jobs.TryGet(Track, JobStage.Verdict, out var job));
        Assert.Equal(JobStatus.Canceled, job.Status);
    }

    private async Task PressAsync(TrackRow row)
    {
        // Neither button's action reaches these two; a null service cannot be registered.
        var services = new ServiceCollection()
            .AddSingleton(Unused<LookalikeAnswer>())
            .AddSingleton(Unused<KeyCalls>())
            .AddSingleton(_instructions)
            .AddSingleton(_jobs)
            .AddSingleton(_set)
            .AddSingleton(new VerdictControl())
            .AddSingleton(
                new TracksService(
                    new TracksReads(() => new TracksView { Rows = [row] }),
                    new StageHub()
                )
            )
            .AddSingleton(new ActionLog(Path.Combine(_root, "actions.jsonl")))
            .AddSingleton(
                new ArtTrackLookup(
                    new NothingRuns(),
                    new CratesidePaths { ArtTracksFile = Path.Combine(_root, "art.json") },
                    TimeProvider.System
                )
            )
            .AddSingleton(_signals);
        await using var provider = services.BuildServiceProvider();
        using var renderer = new ClickRenderer(provider);

        await renderer.PressAsync<TrackFindings>(
            ParameterView.FromDictionary(new Dictionary<string, object?> { ["Row"] = row }),
            "Use it anyway"
        );
    }

    private static T Unused<T>()
        where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    private sealed class NothingRuns : IProcessRunner
    {
        public Task<ProcessOutcome> RunAsync(
            ProcessRequest request,
            CancellationToken ct = default
        ) => throw new IOException("nothing is run here");
    }

#pragma warning disable BL0006 // The frames are how a button is found without a browser.
    private sealed class ClickRenderer(IServiceProvider services)
        : Renderer(services, NullLoggerFactory.Instance)
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public Task PressAsync<TComponent>(ParameterView parameters, string label)
            where TComponent : IComponent =>
            Dispatcher.InvokeAsync(async () =>
            {
                var id = AssignRootComponentId(InstantiateComponent(typeof(TComponent)));
                await RenderRootComponentAsync(id, parameters);
                await DispatchEventAsync(HandlerOf(id, label), null, new MouseEventArgs());
            });

        private ulong HandlerOf(int component, string label)
        {
            var range = GetCurrentRenderTreeFrames(component);
            var frames = range.Array.AsSpan(0, range.Count);

            for (var i = 0; i < frames.Length; i++)
            {
                if (
                    frames[i]
                    is not { FrameType: RenderTreeFrameType.Element, ElementName: "button" }
                )
                    continue;

                var inside = frames.Slice(i, frames[i].ElementSubtreeLength).ToArray();

                if (
                    inside.Any(frame =>
                        frame.FrameType is RenderTreeFrameType.Text or RenderTreeFrameType.Markup
                        && (frame.TextContent ?? frame.MarkupContent).Contains(label)
                    )
                )
                    return inside
                        .First(frame =>
                            frame is { FrameType: RenderTreeFrameType.Attribute }
                            && frame.AttributeEventHandlerId > 0
                        )
                        .AttributeEventHandlerId;
            }

            throw new InvalidOperationException($"no button says {label}");
        }

        protected override void HandleException(Exception exception) => throw exception;

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) =>
            Task.CompletedTask;
    }
#pragma warning restore BL0006
}
