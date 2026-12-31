using System.Reflection;
using System.Runtime.CompilerServices;
using Crateside.Components;
using Crateside.Components.Pages;
using Crateside.Core.Orchestration.Edits;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Crateside.Tests.Components;

/// <summary>A component left while its script is still coming names none of its elements to it.</summary>
public sealed class LeavingEarlyTests
{
    private const BindingFlags Members =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Theory]
    [InlineData(typeof(Dashboard))]
    [InlineData(typeof(Crateside.Components.Pages.Tracks))]
    [InlineData(typeof(WarpView))]
    [InlineData(typeof(Player))]
    [InlineData(typeof(HeaderSearch))]
    [InlineData(typeof(KeyPicker))]
    [InlineData(typeof(PageEntry))]
    public async Task Left_before_the_import_finishes(Type type)
    {
        var js = new SlowJs(slow: "import");
        var component = Draw(type, js);
        var rendering = Render(component);

        await LeaveAsync(component);
        js.Arrival.SetResult();
        await rendering;

        Assert.Empty(js.Named);
    }

    [Fact]
    public async Task A_dashboard_left_while_its_first_watch_is_coming_starts_no_second_and_ends_it()
    {
        var js = new SlowJs(slow: "watch");
        var dashboard = Draw(typeof(Dashboard), js);
        var rendering = Render(dashboard);

        await LeaveAsync(dashboard);
        js.Arrival.SetResult();
        await rendering;

        Assert.Equal(["watch"], js.Named);
        Assert.Contains("dispose", js.Calls);
    }

    /// <summary>A component with every service a bare stand-in and every element on the page.</summary>
    private static ComponentBase Draw(Type type, IJSRuntime js)
    {
        var component = (ComponentBase)Activator.CreateInstance(type)!;

        foreach (var property in type.GetProperties(Members))
        {
            if (property.PropertyType == typeof(IJSRuntime))
                property.SetValue(component, js);
            else if (
                (
                    property.IsDefined(typeof(InjectAttribute))
                    || property.PropertyType == typeof(StemEditor)
                ) && property.PropertyType is { IsInterface: false, IsAbstract: false }
            )
                property.SetValue(
                    component,
                    RuntimeHelpers.GetUninitializedObject(property.PropertyType)
                );
        }

        foreach (var field in type.GetFields(Members))
            if (field.FieldType == typeof(ElementReference))
                field.SetValue(
                    component,
                    new ElementReference(field.Name, new WebElementReferenceContext(js))
                );

        // The list page makes its own stem editor, which leaving it disposes.
        if (type.GetField("_stems", Members) is { } stems)
        {
            var editor = RuntimeHelpers.GetUninitializedObject(typeof(StemEditor));
            typeof(StemEditor)
                .GetField("_circuit", Members)!
                .SetValue(editor, new CancellationTokenSource());
            stems.SetValue(component, editor);
        }

        // What asks each of these two for its script: a picker just opened, a result to show.
        if (component is KeyPicker)
            type.GetProperty("OpenRequests")!.SetValue(component, 1);

        if (component is PageEntry)
        {
            var focus = type.GetField("_focus", Members)!;
            focus.SetValue(component, Enum.Parse(focus.FieldType, "Result"));
            var result = type.GetProperty("Result")!;
            result.SetValue(
                component,
                result.PropertyType == typeof(string)
                    ? "Done"
                    : RuntimeHelpers.GetUninitializedObject(result.PropertyType)
            );
        }

        return component;
    }

    private static Task Render(ComponentBase component) =>
        (Task)
            component
                .GetType()
                .GetMethod("OnAfterRenderAsync", Members)!
                .Invoke(component, [true])!;

    private static async Task LeaveAsync(ComponentBase component)
    {
        if (component is IAsyncDisposable asynchronous)
            await asynchronous.DisposeAsync();
        else
            (component as IDisposable)?.Dispose();
    }

    /// <summary>A runtime whose first call of one name answers only when told to.</summary>
    private sealed class SlowJs(string slow) : IJSRuntime, IJSObjectReference
    {
        public TaskCompletionSource Arrival { get; } = new();

        public List<string> Calls { get; } = [];

        /// <summary>The calls that were given an element.</summary>
        public List<string> Named { get; } = [];

        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Calls.Add(identifier);

            if (args?.Any(argument => argument is ElementReference) is true)
                Named.Add(identifier);

            if (identifier == slow)
                await Arrival.Task;

            return typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)this : default!;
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
