using System.Diagnostics;

namespace Crateside.Core.Orchestration.Separation;

/// <summary>
/// Asks the OS whether a process is still alive. Abstracted so the interlock — the one piece
/// that must not be got wrong — is testable without spawning anything.
/// </summary>
public interface IProcessProbe
{
    /// <summary>
    /// The start time of a live process — what tells it from a reused PID — or false if none runs
    /// under this id.
    /// </summary>
    bool TryGetStartTime(int processId, out DateTimeOffset startedAt);

    /// <summary>Ends the process and everything it started, only if this id still names the one started then; false when none was ended.</summary>
    bool TryStop(int processId, DateTimeOffset startedAt);
}

/// <summary>The real one.</summary>
public sealed class SystemProcessProbe : IProcessProbe
{
    public bool TryGetStartTime(int processId, out DateTimeOffset startedAt)
    {
        startedAt = default;

        try
        {
            using var process = Process.GetProcessById(processId);

            if (process.HasExited)
                return false;

            startedAt = process.StartTime;

            return true;
        }
        // No such process is the ordinary answer, not a fault. Access-denied means the id
        // belongs to something we do not own — which is equally "not our separation".
        catch (Exception ex)
            when (ex is ArgumentException or InvalidOperationException or SystemException)
        {
            return false;
        }
    }

    public bool TryStop(int processId, DateTimeOffset startedAt)
    {
        try
        {
            using var process = Process.GetProcessById(processId);

            if (process.HasExited || Math.Abs((process.StartTime - startedAt).TotalSeconds) >= 1)
                return false;

            process.Kill(entireProcessTree: true);

            return process.WaitForExit(TimeSpan.FromSeconds(30));
        }
        catch (Exception ex)
            when (ex is ArgumentException or InvalidOperationException or SystemException)
        {
            return false;
        }
    }
}
