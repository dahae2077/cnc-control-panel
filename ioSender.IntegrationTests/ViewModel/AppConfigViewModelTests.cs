using ioSender.Core.Communication;
using ioSender.UI.Services;
using ioSender.UI.ViewModels;

namespace ioSender.IntegrationTests.ViewModel;

/// <summary>
/// Tests for AppConfigViewModel: theme/jog mode inverses, baud rate list and
/// the load/save round trip through IAppConfigService.
/// </summary>
public class AppConfigViewModelTests
{
    private readonly IAppConfigService _config;

    public AppConfigViewModelTests()
    {
        _config = Substitute.For<IAppConfigService>();

        // Honour the documented contract: return the supplied default when the key is missing.
        _config.GetString(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
               .Returns(ci => ci.ArgAt<string>(2));
        _config.GetInt(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>())
               .Returns(ci => ci.ArgAt<int>(2));
        _config.GetBool(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>())
               .Returns(ci => ci.ArgAt<bool>(2));
    }

    private AppConfigViewModel Create(IThemeService? theme = null) => new(_config, theme);

    [Fact]
    public void ThemeChange_IsAppliedThroughIThemeService()
    {
        var theme = Substitute.For<IThemeService>();
        var vm = Create(theme);

        vm.IsDarkTheme = true;
        theme.Received(1).Apply(true);

        vm.IsLightTheme = true;
        theme.Received(1).Apply(false);
    }

    [Fact]
    public void ThemeDefaults_ToDark_WhenNoConfigurationIsStored()
    {
        var vm = Create();

        vm.IsDarkTheme.Should().BeTrue();
        vm.IsLightTheme.Should().BeFalse();
    }

    [Fact]
    public void IsLightTheme_IsInverseOf_IsDarkTheme()
    {
        var vm = Create();

        vm.IsDarkTheme = true;
        vm.IsLightTheme.Should().BeFalse();

        vm.IsLightTheme = true;
        vm.IsDarkTheme.Should().BeFalse();
    }

    [Fact]
    public void IsJogContinuousMode_IsInverseOf_IsJogStepMode()
    {
        var vm = Create();

        vm.IsJogStepMode = true;
        vm.IsJogContinuousMode.Should().BeFalse();

        vm.IsJogContinuousMode = true;
        vm.IsJogStepMode.Should().BeFalse();
    }

    [Fact]
    public void AvailableBaudRates_ContainsCommonRates()
    {
        var vm = Create();

        vm.AvailableBaudRates.Should().Contain(115200);
        vm.AvailableBaudRates.Should().Contain(9600);
    }

    [Fact]
    public void JogStepPresets_HasFiveEntries()
    {
        var vm = Create();

        vm.JogStepPresets.Should().HaveCount(5);
        vm.JogStepPresets.Should().Contain(0.01);
    }

    [Fact]
    public void Defaults_AreSensibleWhenNoConfigurationIsStored()
    {
        var vm = Create();

        vm.DefaultPort.Should().Be("COM1");
        vm.DefaultBaudRate.Should().Be(115200);
        vm.DefaultJogFeedRate.Should().Be(1000);
        vm.DefaultJogStepIndex.Should().Be(1);
        vm.IsJogStepMode.Should().BeTrue();
        vm.DefaultStreamType.Should().Be(StreamType.Serial);
    }

    [Fact]
    public void SaveConfig_PersistsAllSettings()
    {
        var vm = Create();
        vm.DefaultPort = "COM7";
        vm.DefaultBaudRate = 921600;
        vm.DefaultJogFeedRate = 2500;
        vm.DefaultJogStepIndex = 3;
        vm.IsJogStepMode = false;
        vm.IsDarkTheme = true;

        vm.SaveConfigCommand.Execute(null);

        _config.Received(1).SetString("AppConfig", "DefaultPort", "COM7");
        _config.Received(1).SetInt("AppConfig", "DefaultBaudRate", 921600);
        _config.Received(1).SetInt("AppConfig", "DefaultJogFeedRate", 2500);
        _config.Received(1).SetInt("AppConfig", "DefaultJogStepIndex", 3);
        _config.Received(1).SetBool("AppConfig", "IsJogStepMode", false);
        _config.Received(1).SetBool("AppConfig", "IsDarkTheme", true);
        _config.Received(1).Save();
    }

    [Fact]
    public void LoadConfig_RestoresPersistedSettings()
    {
        _config.GetString("AppConfig", "DefaultPort", Arg.Any<string>()).Returns("COM9");
        _config.GetInt("AppConfig", "DefaultBaudRate", Arg.Any<int>()).Returns(57600);
        _config.GetInt("AppConfig", "DefaultJogFeedRate", Arg.Any<int>()).Returns(800);
        _config.GetInt("AppConfig", "DefaultJogStepIndex", Arg.Any<int>()).Returns(4);
        _config.GetBool("AppConfig", "IsJogStepMode", Arg.Any<bool>()).Returns(false);

        var vm = Create();

        vm.DefaultPort.Should().Be("COM9");
        vm.DefaultBaudRate.Should().Be(57600);
        vm.DefaultJogFeedRate.Should().Be(800);
        vm.DefaultJogStepIndex.Should().Be(4);
        vm.IsJogContinuousMode.Should().BeTrue();
    }
}