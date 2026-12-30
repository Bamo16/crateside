using Crateside.Components;
using Crateside.Core.Orchestration.Jobs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace Crateside.Tests.Components;

#pragma warning disable BL0006 // The render batch is the only place a reused element shows.
public sealed class ActivityRowKeyTests
{
    [Fact]
    public async Task A_new_action_on_top_points_no_earlier_cover_at_another_track()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<IJSRuntime>(new NoScript())
            .BuildServiceProvider();
        using var renderer = new RecordingRenderer(services);

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var id = renderer.Add(typeof(ActivityRows));

            await renderer.RenderAsync(id, Rows(Action(1, "aaaaaaaaaaa")));
            renderer.Repointed.Clear();
            await renderer.RenderAsync(
                id,
                Rows(Action(2, "bbbbbbbbbbb"), Action(1, "aaaaaaaaaaa"))
            );
        });

        Assert.DoesNotContain("src", renderer.Repointed);
    }

    private static ActivityAction Action(int sequence, string track) =>
        new()
        {
            Sequence = sequence,
            Id = string.Empty,
            TrackKey = track,
            StartedAt = new DateTimeOffset(2026, 12, 29, 12, sequence, 0, TimeSpan.Zero),
            State = ActivityState.Done,
            Text = "done",
        };

    private static ParameterView Rows(params ActivityAction[] actions) =>
        ParameterView.FromDictionary(
            new Dictionary<string, object?>
            {
                ["Actions"] = actions,
                ["Now"] = new DateTimeOffset(2026, 12, 29, 13, 0, 0, TimeSpan.Zero),
            }
        );

    /// <summary>Notes each attribute a later render changes on an element it kept.</summary>
    private sealed class RecordingRenderer(IServiceProvider services)
        : Renderer(services, NullLoggerFactory.Instance)
    {
        public List<string> Repointed { get; } = [];

        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public int Add(Type component) => AssignRootComponentId(InstantiateComponent(component));

        public Task RenderAsync(int id, ParameterView parameters) =>
            RenderRootComponentAsync(id, parameters);

        protected override void HandleException(Exception exception) => throw exception;

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch)
        {
            var frames = renderBatch.ReferenceFrames.Array;

            foreach (
                var diff in renderBatch.UpdatedComponents.Array.Take(
                    renderBatch.UpdatedComponents.Count
                )
            )
            {
                foreach (var edit in diff.Edits)
                {
                    if (edit.Type is RenderTreeEditType.SetAttribute)
                        Repointed.Add(frames[edit.ReferenceFrameIndex].AttributeName);
                }
            }

            return Task.CompletedTask;
        }
    }

    internal sealed class NoScript : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args
        ) => default;
    }
}
