namespace Crateside.Core;

/// <summary>How many of a filter's stored readings were made by its pinned build, and how many by another (ADR 0108).</summary>
public sealed record BuildCounts(int OnPin, int Behind)
{
    public int Total => OnPin + Behind;
}
