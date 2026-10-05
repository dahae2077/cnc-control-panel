/*
 * UiCollection.cs - part of GrblPilot UI tests
 *
 * Serialises UI scenarios: they share one desktop, one Application and one window at a time.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UITests.Support;

/// <summary>
/// Every UI scenario runs in this collection, which xUnit runs one at a time. Scenarios share the
/// process-wide <c>Application</c>, the window it hosts and the desktop they must not disturb, so
/// running them concurrently would test things nobody can reason about.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class UiCollection
{
    /// <summary>Collection name used by <see cref="UiTestBase"/>.</summary>
    public const string Name = "grblpilot-ui";
}
