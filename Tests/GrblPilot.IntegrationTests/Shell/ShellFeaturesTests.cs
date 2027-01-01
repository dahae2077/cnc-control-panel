using GrblPilot.Core.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Extensions;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Shell;

namespace GrblPilot.IntegrationTests.Shell;

/// <summary>
/// Pins the shell composition: the shell asks the feature modules for the ViewModels it binds
/// instead of taking twenty constructor parameters.
/// </summary>
/// <remarks>
/// Composed through the shared UI layer, so this needs no UI framework: the shell's ViewModel and the
/// feature modules live there, and only a window needs a head.
/// </remarks>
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

    [Fact]
    public void TheDroDecimalPlaces_FollowTheApplicationSettings()
    {
        using ServiceProvider provider = SharedComposition.Create().BuildServiceProvider();
        var main = provider.GetRequiredService<MainViewModel>();
        main.Status.Dro.DecimalPlaces.Should().Be(main.AppConfig!.DroDecimalPlaces);

        main.AppConfig.DroDecimalPlaces = 1;

        main.Status.Dro.DecimalPlaces.Should().Be(1, "the DRO redraws at once, not after a restart");
    }

    /// <summary>
    /// Every ViewModel the shell exposes is composed from a registered feature. A property added
    /// without its feature module — or a feature dropped from <c>FeatureModules.All</c> — fails here
    /// instead of showing the operator an empty panel.
    /// </summary>
    [Fact]
    public void MainViewModel_ExposesOnlyComposedFeatures()
    {
        var services = SharedComposition.Create();

        using ServiceProvider provider = services.BuildServiceProvider();
        var main = provider.GetRequiredService<MainViewModel>();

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
