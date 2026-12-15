namespace ThunderPropagator.UnitTests.SystemResourceMonitor.Integration;

/// <summary>
/// Runs the load-generating integration tests one class at a time. They measure machine-wide
/// CPU and memory, so tests that run in parallel would pollute each other's baselines.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SystemLoadCollection
{
    public const string Name = "SystemLoad";
}
