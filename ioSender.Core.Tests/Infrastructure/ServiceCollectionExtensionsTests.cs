/*
 * ServiceCollectionExtensionsTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using Microsoft.Extensions.DependencyInjection;
using ioSender.Infrastructure;

namespace ioSender.Core.Tests.Infrastructure;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddIoSenderInfrastructure_RegistersStreamFactory()
    {
        var services = new ServiceCollection();
        services.AddIoSenderInfrastructure();

        var factoryDescriptor = services.FirstOrDefault(
            s => s.ServiceType == typeof(IStreamFactory));
        factoryDescriptor.Should().NotBeNull();
        factoryDescriptor!.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddIoSenderInfrastructure_RegistersCommunicationService()
    {
        var services = new ServiceCollection();
        services.AddIoSenderInfrastructure();

        var serviceDescriptor = services.FirstOrDefault(
            s => s.ServiceType == typeof(ICommunicationService));
        serviceDescriptor.Should().NotBeNull();
        serviceDescriptor!.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }
}
