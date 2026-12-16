using AbleKit.Analysis;

namespace Crateside.Tests;

/// <summary>
/// Compares warp markers by where they sit. A marker read from a file carries Live's id, and one a
/// test builds has none, so record equality would call the same warp different.
/// </summary>
internal sealed class MarkerPositions : IEqualityComparer<WarpMarker>
{
    public static readonly MarkerPositions Comparer = new();

    public bool Equals(WarpMarker left, WarpMarker right) => left.SamePositionAs(right);

    public int GetHashCode(WarpMarker marker) => HashCode.Combine(marker.Seconds, marker.Beat);
}
