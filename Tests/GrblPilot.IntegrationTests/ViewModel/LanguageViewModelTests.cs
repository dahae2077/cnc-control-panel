using FluentAssertions;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;
using NSubstitute;

namespace GrblPilot.IntegrationTests.ViewModel;

public sealed class LanguageViewModelTests
{
    private static ILocalizationService CreateLocalization(string initial = "ko-KR", params string[] supported)
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(supported.Length > 0 ? supported : ["ko-KR", "en-US"]);
        localization.CurrentCulture.Returns(initial);
        return localization;
    }

    [Fact]
    public void MenuItems_ReflectSupportedCulturesAndMarkActiveLanguage()
    {
        var localization = CreateLocalization(initial: "en-US");

        var vm = new LanguageViewModel(localization);

        vm.MenuItems.Select(x => x.Code).Should().Equal("ko-KR", "en-US");
        vm.MenuItems.Select(x => x.AutomationId).Should().Equal(
            "shell.menu.settings.language.ko-KR",
            "shell.menu.settings.language.en-US");
        vm.MenuItems[0].IsActive.Should().BeFalse();
        vm.MenuItems[1].IsActive.Should().BeTrue();
    }

    [Fact]
    public void SelectCommand_AppliesLanguageAndMovesActiveMark()
    {
        var localization = CreateLocalization(initial: "ko-KR");
        var vm = new LanguageViewModel(localization);

        vm.MenuItems[1].SelectCommand.Execute(vm.MenuItems[1].Option);

        localization.Received(1).Apply("en-US");
        vm.CurrentCulture.Should().Be("en-US");
        vm.MenuItems[0].IsActive.Should().BeFalse();
        vm.MenuItems[1].IsActive.Should().BeTrue();
    }

    [Fact]
    public void CultureChanged_SynchronizesActiveMenuItem()
    {
        var localization = CreateLocalization(initial: "ko-KR");
        var vm = new LanguageViewModel(localization);

        localization.CultureChanged += Raise.Event<EventHandler<string>>(localization, "en-US");

        vm.CurrentCulture.Should().Be("en-US");
        vm.SelectedLanguage?.Code.Should().Be("en-US");
        vm.MenuItems[0].IsActive.Should().BeFalse();
        vm.MenuItems[1].IsActive.Should().BeTrue();
    }
}
