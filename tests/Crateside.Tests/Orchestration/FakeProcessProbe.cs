using Crateside.Core.Orchestration.Separation;

namespace Crateside.Tests.Orchestration;

/// <summary>A process table the test controls, so the interlock can be exercised without one.</summary>
internal sealed class FakeProcessProbe : IProcessProbe
{
    public Dictionary<int, DateTimeOffset> Running { get; } = [];

    public List<int> Stopped { get; } = [];

    public bool TryGetStartTime(int processId, out DateTimeOffset startedAt) =>
        Running.TryGetValue(processId, out startedAt);

    public bool TryStop(int processId, DateTimeOffset startedAt)
    {
        if (!Running.TryGetValue(processId, out var running) || running != startedAt)
            return false;

        Running.Remove(processId);
        Stopped.Add(processId);

        return true;
    }
}
