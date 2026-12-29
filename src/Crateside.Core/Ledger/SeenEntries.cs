namespace Crateside.Core.Ledger;

/// <summary>A file seen without a keyword of a song's that crateside no longer wants.</summary>
public sealed record SeenFile(string Song, string Path, string Keyword);

/// <summary>How a <see cref="SeenFile"/> is kept beside its song's answers.</summary>
public static class SeenEntries
{
    public static string Of(string path, string keyword) => $"{path}|{keyword}";

    public static bool IsOf(string entry, string keyword) =>
        entry.EndsWith($"|{keyword}", StringComparison.Ordinal);

    /// <summary>What is held and what was just seen, less the keywords no longer retired.</summary>
    internal static IReadOnlyList<string> Kept(
        IEnumerable<string> held,
        IEnumerable<string> seen,
        IEnumerable<string> retired
    )
    {
        var keywords = retired.ToArray();

        return
        [
            .. held.Union(seen, StringComparer.OrdinalIgnoreCase)
                .Where(entry => keywords.Any(keyword => IsOf(entry, keyword))),
        ];
    }
}
