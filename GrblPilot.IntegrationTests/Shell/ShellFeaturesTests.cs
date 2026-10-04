using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Shell;
using Microsoft.Extensions.Hosting;

namespace GrblPilot.IntegrationTests.Shell;

/// <summary>
/// Pins the shell composition: the shell asks the feature modules for the ViewModels it binds
/// instead of taking twenty constructor parameters
/// (docs/feature-modules-redesign.md §2.1·§4-2).
/// </summary>
public class ShellFeaturesTests
{
    private static IShellFeatures Empty() =>
        new ShellFeatures(new ServiceCollection().BuildServiceProvider());

    [Fact]
    public void Require_Throws_WhenNoFeatureRegisteredTheViewModel()
    {
        Action act = () => Empty().Require<ConnectionViewModel>();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*ConnectionViewModel*FeatureModules.All*",
                "the error names the missing ViewModel and where to add its feature");
    }

    [Fact]
    public void Optional_ReturnsNull_WhenNoFeatureRegisteredTheViewModel()
    {
        Empty().Optional<ConnectionViewModel>().Should().BeNull();
    }

    [Fact]
    public void Require_ReturnsTheViewModelTheFeatureRegistered()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<ICommunicationService>());
        services.AddSingleton<ConnectionViewModel>();

        IShellFeatures features = new ShellFeatures(services.BuildServiceProvider());

        features.Require<ConnectionViewModel>().Should().NotBeNull();
    }

    /// <summary>
    /// Every ViewModel the shell exposes is composed from a registered feature. A property added
    /// without its feature module — or a feature dropped from <c>FeatureModules.All</c> — fails here
    /// instead of showing the operator an empty panel.
    /// </summary>
    [AvaloniaFact]
    public void MainViewModel_ExposesOnlyComposedFeatures()
    {
        using IHost host = Host.CreateDefaultBuilder([])
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .Build();

        var main = host.Services.GetRequiredService<MainViewModel>();

        var exposed = typeof(MainViewModel).GetProperties()
            .Where(property => property.PropertyType.Name.EndsWith("ViewModel", StringComparison.Ordinal))
            .ToList();

        exposed.Should().HaveCountGreaterThan(10,
            "the shell binds the machine, program and configuration panels");

        foreach (var property in exposed)
        {
            property.GetValue(main).Should().NotBeNull(
                $"MainViewModel.{property.Name} must come from a registered feature module");
        }
    }
}
