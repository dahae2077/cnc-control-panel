/*
 * SimulatorOnlyNetworkTests.cs - part of GrblPilot UI tests
 *
 * Contract: a scenario cannot find or open a controller that is not on this computer.
 *
 * v0.01 / 2026-12-29
 */

using GrblPilot.App.Extensions;
using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.UITests.Services;

public sealed class SimulatorOnlyNetworkTests
{
    [Fact]
    public async Task Discovery_FindsNothing()
    {
        await using ServiceProvider provider = Compose();

        (await provider.GetRequiredService<IGrblHalDiscoveryService>().DiscoverAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task EveryConnector_RefusesAnEndpointThatIsNotLoopback()
    {
        if (RealMachineFactAttribute.IsOptedIn)
            return;

        await using ServiceProvider provider = Compose();
        IStreamConnector[] connectors = provider.GetServices<IStreamConnector>().ToArray();
        connectors.Should().NotBeEmpty();

        // 192.0.2.0/24 is reserved for documentation, so even a broken guard reaches no one's machine.
        foreach (IStreamConnector connector in connectors)
        {
            Func<Task> connect = () => connector.ConnectAsync("192.0.2.1:23", _ => { }, CancellationToken.None);

            await connect.Should().ThrowAsync<InvalidOperationException>().WithMessage("*not loopback*");
        }
    }

    [Theory]
    [InlineData("127.0.0.1:2324", true)]
    [InlineData("localhost:23", true)]
    [InlineData("ws://127.0.0.1:81", true)]
    [InlineData("192.168.0.30:8887", false)]
    [InlineData("ws://192.168.1.50:81", false)]
    [InlineData("COM1", false)]
    [InlineData("", false)]
    public void OnlyThisComputer_IsLoopback(string endpoint, bool expected) =>
        SimulatorOnlyNetwork.IsLoopback(endpoint).Should().Be(expected);

    private static ServiceProvider Compose()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGrblPilotApp();
        SimulatorOnlyNetwork.Apply(services);
        return services.BuildServiceProvider();
    }
}
