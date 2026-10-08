/*
 * HostCompositionUiTests.cs - part of GrblPilot UI tests
 *
 * Holds the composition the WPF host is responsible for: the background services that keep the
 * readouts live and the machine model mirror.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Machine;
using GrblPilot.Wpf.App.Services;
using Microsoft.Extensions.Hosting;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// A host that boots but forgot a background service looks exactly like a working one — until the DRO
/// freezes. These scenarios make the registration itself observable.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class HostCompositionUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheHostStartsTheStatusPollingAndMachineModelServices() =>
        RunScenario("host-background-services", (session, _) =>
        {
            var hosted = session.Services.GetServices<IHostedService>().ToList();

            hosted.Should().ContainSingle(service => service is StatusPollingService,
                "without the poll loop every reading stays frozen until the user presses refresh");
            hosted.Should().ContainSingle(service => service is MachineModelService,
                "the machine model mirror only follows the controller once it is built");

            Output.WriteLine($"hosted services: {string.Join(", ", hosted.Select(s => s.GetType().Name))}");
        });

    [Fact]
    public void TheMachineModelMirrorIsLiveInTheContainer() =>
        RunScenario("host-machine-model", (session, _) =>
        {
            var updater = session.Services.GetService<IMachineModelUpdater>();

            updater.Should().NotBeNull(
                "the viewer reads travel limits from the model, so it has to exist in the graph");
        });
}
