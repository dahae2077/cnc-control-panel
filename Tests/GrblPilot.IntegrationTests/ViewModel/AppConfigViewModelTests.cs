using GrblPilot.Core.Communication;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.AppConfig;

namespace GrblPilot.IntegrationTests.ViewModel;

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

    private AppConfigViewModel Create(IThemeService? theme = null, ILocalizationService? localization = null) =>
        new(_config, theme, localization);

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
        vm.DefaultJogFeedRate.Should().Be(100);
        vm.DefaultJogStepIndex.Should().Be(1);
        vm.DefaultJogCustomStep.Should().Be("0.001");
        vm.JogStepSlot1.Should().Be("continuous");
        vm.JogStepSlot2.Should().Be("0.01");
        vm.JogStepSlot3.Should().Be("0.1");
        vm.JogStepSlot4.Should().Be("1");
        vm.DefaultJogCustomFeed.Should().Be("1500");
        vm.JogFeedSlot1.Should().Be("100");
        vm.JogFeedSlot2.Should().Be("500");
        vm.JogFeedSlot3.Should().Be("1000");
        vm.JogFeedSlot4.Should().Be("2000");
        vm.IsJogStepMode.Should().BeFalse();
        vm.DefaultStreamType.Should().Be(StreamType.Serial);
        vm.StartMaximized.Should().BeFalse();
        vm.DroDecimalPlaces.Should().Be(3);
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
        vm.StartMaximized = true;
        vm.DroDecimalPlaces = 2;

        vm.SaveConfigCommand.Execute(null);

        _config.Received(1).SetString("AppConfig", "DefaultPort", "COM7");
        _config.Received(1).SetInt("AppConfig", "DefaultBaudRate", 921600);
        _config.Received(1).SetInt("AppConfig", "DefaultJogFeedRate", 2500);
        _config.Received(1).SetInt("AppConfig", "DefaultJogStepIndex", 3);
        _config.Received(1).SetBool("AppConfig", "IsJogStepMode", false);
        _config.Received(1).SetBool("AppConfig", "IsDarkTheme", true);
        _config.Received(1).SetBool("AppConfig", "StartMaximized", true);
        _config.Received(1).SetInt("AppConfig", "DroDecimalPlaces", 2);
        _config.Received(1).Save();
    }

    /// <summary>
    /// The dialog has no OK button, so closing it is the save. The host calls
    /// <see cref="ISaveOnClose.Save"/>; this pins that the close hook writes the jog defaults.
    /// </summary>
    [Fact]
    public void Save_ThroughTheCloseHook_PersistsTheJogDefaults()
    {
        var vm = Create();
        vm.DefaultJogStepIndex = 4;
        vm.DefaultJogFeedRate = 2500;

        vm.Save();

        _config.Received(1).SetInt("AppConfig", "DefaultJogStepIndex", 4);
        _config.Received(1).SetInt("AppConfig", "DefaultJogFeedRate", 2500);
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
        _config.GetBool("AppConfig", "StartMaximized", Arg.Any<bool>()).Returns(true);

        var vm = Create();

        vm.DefaultPort.Should().Be("COM9");
        vm.DefaultBaudRate.Should().Be(57600);
        vm.DefaultJogFeedRate.Should().Be(800);
        vm.DefaultJogStepIndex.Should().Be(4);
        vm.IsJogContinuousMode.Should().BeTrue();
        vm.StartMaximized.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, 1)]
    [InlineData(99, 4)]
    public void LoadConfig_KeepsTheDroDecimalPlacesInRange(int stored, int expected)
    {
        _config.GetInt("AppConfig", "DroDecimalPlaces", Arg.Any<int>()).Returns(stored);

        Create().DroDecimalPlaces.Should().Be(expected);
    }

    [Fact]
    public void DroDecimalChoices_AreIndexedByDecimalPlaces()
    {
        Create().DroDecimalChoices.Should().Equal("0", "0.0", "0.00", "0.000", "0.0000");
    }

    [Fact]
    public void DiscardChanges_RestoresTheDroDecimalPlaces()
    {
        var vm = Create();
        vm.DroDecimalPlaces = 1;
        vm.HasUnsavedChanges.Should().BeTrue();

        vm.DiscardChanges();

        vm.DroDecimalPlaces.Should().Be(3);
        vm.HasUnsavedChanges.Should().BeFalse();
    }

    // ── Language selection ──────────────────────────────

    [Fact]
    public void Languages_MatchTheSupportedCultures_InOrder()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR", "en-US" });

        var languages = Create(localization: localization).Languages;

        languages.Select(l => l.Code).Should().Equal("ko-KR", "en-US");
        languages.Select(l => l.Name).Should().Equal("한국어", "English");
    }

    /// <summary>
    /// The first option must apply the default culture. The app-settings combo previously
    /// listed "English" first while index 0 applied <c>ko-KR</c>, so selecting English
    /// switched to Korean.
    /// </summary>
    [Fact]
    public void FirstLanguageOption_AppliesTheDefaultCulture()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR", "en-US" });
        var vm = Create(localization: localization);

        vm.SelectedLanguageIndex = 1; // move away from the default
        vm.SelectedLanguageIndex = 0; // ...and back to the first option

        vm.Languages[0].Name.Should().Be("한국어");
        localization.Received(1).Apply("ko-KR");
    }

    [Fact]
    public void SelectingALanguage_AppliesItImmediately()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR", "en-US" });
        var vm = Create(localization: localization);

        vm.SelectedLanguageIndex = 1;

        localization.Received(1).Apply("en-US");
    }

    [Fact]
    public void LanguageList_OffersOnlyTheSupportedCultures()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR", "en-US" });

        // Six languages used to be offered against two supported cultures.
        Create(localization: localization).Languages.Should().HaveCount(2);
    }

    [Fact]
    public void PersistedLanguage_IsApplied_WhenTheViewModelIsCreated()
    {
        _config.GetInt("AppConfig", "SelectedLanguageIndex", Arg.Any<int>()).Returns(1);
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR", "en-US" });

        var vm = Create(localization: localization);

        vm.SelectedLanguageIndex.Should().Be(1);
        localization.Received(1).Apply("en-US");
    }

    [Fact]
    public void OutOfRangeLanguageIndex_IsIgnored()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR" });
        var vm = Create(localization: localization);

        vm.SelectedLanguageIndex = 5;

        localization.DidNotReceive().Apply(Arg.Any<string>());
    }
}