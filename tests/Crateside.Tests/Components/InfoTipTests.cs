using System.Reflection;
using Crateside.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Crateside.Tests.Components;

public sealed class InfoTipTests
{
    [Fact]
    public async Task A_disposed_tip_ends_its_watch_without_naming_the_element_that_has_left_the_page()
    {
        var js = new RecordingJs();
        var tip = new InfoTip();
        Set(tip, "Js", js);
        Set(tip, "Href", "/settings");
        await (Task)
            typeof(InfoTip)
                .GetMethod("OnAfterRenderAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(tip, [true])!;
        js.Calls.Clear();

        await tip.DisposeAsync();

        Assert.Contains(js.Calls, call => call.Identifier == "dispose");
        Assert.DoesNotContain(
            js.Calls.SelectMany(call => call.Arguments),
            argument => argument is ElementReference
        );
    }

    private static void Set(InfoTip tip, string property, object value) =>
        typeof(InfoTip)
            .GetProperty(
                property,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
            )!
            .SetValue(tip, value);

    private sealed class RecordingJs : IJSRuntime, IJSObjectReference
    {
        public List<(string Identifier, object?[] Arguments)> Calls { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Calls.Add((identifier, args ?? []));

            return ValueTask.FromResult(
                typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)this : default!
            );
        }

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args
#pragma warning disable BL0016 // A fake runtime, not a caller of one.
        ) => InvokeAsync<TValue>(identifier, args);
#pragma warning restore BL0016

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
