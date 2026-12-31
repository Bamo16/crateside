namespace Crateside.Core;

/// <summary>Replacing a file something else may briefly be holding.</summary>
public static class HeldFile
{
    private const int Tries = 6;

    /// <summary>Moves over the target, trying again after short, growing waits while access is refused.</summary>
    public static void Replace(string source, string target) =>
        Retry(() => File.Move(source, target, overwrite: true), Thread.Sleep);

    public static void Retry(Action act, Action<TimeSpan> wait)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                act();
                return;
            }
            catch (Exception ex)
                when (ex is IOException or UnauthorizedAccessException && attempt < Tries)
            {
                wait(TimeSpan.FromMilliseconds(50 << (attempt - 1)));
            }
        }
    }
}
