namespace Crateside.Core;

/// <summary>A filter's readings on its pinned build, those its worker will read again, and those it cannot for want of a source (ADR 0108).</summary>
public sealed record BuildCounts(int OnPin, int Behind, int NoSource = 0)
{
    public int Total => OnPin + Behind + NoSource;
}
