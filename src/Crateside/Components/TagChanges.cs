namespace Crateside.Components;

/// <summary>
/// Which Change strip of the Tags group is open. One at a time per circuit, so opening one folds the
/// one before it (#193).
/// </summary>
public sealed class TagChanges
{
    /// <summary>The open strip's key, or null when every strip is folded.</summary>
    public string? Open { get; private set; }

    /// <summary>Raised when the open strip changes; the strips redraw.</summary>
    public event Action? Changed;

    public bool IsOpen(string key) => Open == key;

    public void Show(string key)
    {
        Open = key;
        Changed?.Invoke();
    }

    /// <summary>Folds the strip, if it is the one that is open.</summary>
    public void Close(string key)
    {
        if (Open != key)
            return;

        Open = null;
        Changed?.Invoke();
    }
}
