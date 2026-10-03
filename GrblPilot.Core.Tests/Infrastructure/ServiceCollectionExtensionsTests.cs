/*
 * ServiceCollectionExtensionsTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using Microsoft.Extensions.DependencyInjection;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddGrblPilotInfrastructure_RegistersStreamFactory()
    {
        var services = new ServiceCollection();
        services.AddGrblPilotInfrastructure();

        var factoryDescriptor = services.FirstOrDefault(
            s => s.ServiceType == typeof(IStreamFactory));
        factoryDescriptor.Should().NotBeNull();
        factoryDescriptor!.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddGrblPilotInfrastructure_RegistersCommunicationService()
    {
        var services = new ServiceCollection();
        services.AddGrblPilotInfrastructure();

        var serviceDescriptor = services.FirstOrDefault(
            s => s.ServiceType == typeof(ICommunicationService));
        serviceDescriptor.Should().NotBeNull();
        serviceDescriptor!.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }
}
