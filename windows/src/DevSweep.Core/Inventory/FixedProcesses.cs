namespace DevSweep.Core.Inventory;

/// <summary>A fixed list of running process names, for tests.</summary>
public sealed class FixedProcesses(params string[] names) : IRunningProcesses
{
    /// <summary>Program files the fake processes run from.</summary>
    public IReadOnlyList<string> Programs { get; init; } = [];

    public IReadOnlyList<string> Names() => names;

    public IReadOnlyList<string> ExecutablePaths() => Programs;
}
