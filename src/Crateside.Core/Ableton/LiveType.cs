using AbleKit.Tags;

namespace Crateside.Core.Ableton;

/// <summary>A sample's <c>Type</c> as Live holds it, which crateside's pages go by over what the file was made as (ADR 0131).</summary>
public static class LiveType
{
    /// <summary>The tag; empty where the person took it off, null where Live says nothing.</summary>
    /// <param name="indexed">Live's index, which has a change before the tag store does.</param>
    public static string? Of(string path, FolderInfo? indexed, FolderInfo? stored)
    {
        var seen = indexed is not null && indexed.TryGet(path, out var live) ? live : null;
        var held = stored is not null && stored.TryGet(path, out var kept) ? kept : null;

        return seen?.Type
            ?? held?.Type
            ?? (
                held?.HiddenKeywords.Any(keyword => keyword.Split('|') is ["Type", _]) is true
                    ? string.Empty
                    : null
            );
    }

    /// <summary>The type a page goes by; null for none.</summary>
    public static string? Or(string? live, string? madeAs) =>
        live switch
        {
            null => madeAs,
            "" => null,
            _ => live,
        };
}
