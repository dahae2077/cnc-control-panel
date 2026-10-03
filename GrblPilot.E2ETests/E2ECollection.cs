namespace GrblPilot.E2ETests;

/// <summary>
/// Every end-to-end scenario belongs to this collection, so they run one at a time. Each
/// scenario owns a real window, a real host and the process-wide Avalonia log sink, none of
/// which can be shared or overlapped.
/// </summary>
[CollectionDefinition(E2ECollection.Name, DisableParallelization = true)]
public sealed class E2ECollection
{
    /// <summary>Collection name used by every E2E test class.</summary>
    public const string Name = "e2e";
}
