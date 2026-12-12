namespace Crateside.Core.Warps;

/// <summary>
/// Carries crateside's records about a stem's sidecar with the file when it is moved or renamed
/// (ADR 0122). The move keeps the sidecar's size and write time, so the records stay valid.
/// </summary>
public sealed class WarpRecords(
    WrittenWarps written,
    SavedWarps saved,
    RetypedWarps retyped,
    LiveAnalyses waiting,
    TransientOrigins origins
)
{
    /// <summary>Re-files every record kept under <paramref name="from"/> under <paramref name="to"/>.</summary>
    public void Moved(string from, string to)
    {
        written.Moved(from, to);
        saved.Moved(from, to);
        retyped.Moved(from, to);
        waiting.Moved(from, to);
        origins.Moved(from, to);
    }
}
