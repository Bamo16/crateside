using Microsoft.JSInterop;

namespace Crateside.Components;

internal static class ComponentScript
{
    /// <summary>A component's script; null, with the module let go, when the component left the page while it was on its way.</summary>
    public static async ValueTask<IJSObjectReference?> ImportUnlessLeftAsync(
        this IJSRuntime js,
        string path,
        Func<bool> left
    )
    {
        var module = await js.InvokeAsync<IJSObjectReference>("import", path);

        if (!left())
            return module;

        await module.DisposeAsync();

        return null;
    }
}
