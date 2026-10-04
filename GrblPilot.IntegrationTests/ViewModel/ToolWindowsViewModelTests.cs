using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.ToolWindows;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for ToolWindowsViewModel: each command must hand the matching
/// ViewModel to the injected IWindowService, and nothing else.
/// </summary>
public class ToolWindowsViewModelTests
{
    private readonly IWindowService _windows = Substitute.For<IWindowService>();
    private readonly ConnectionViewModel _connection;
    private readonly LanguageViewModel _language;
    private readonly AboutViewModel _about;
    private readonly ErrorsAndAlarmsViewModel _errors;
    private readonly ToolWindowsViewModel _vm;

    public ToolWindowsViewModelTests()
    {
        _connection = new ConnectionViewModel(Substitute.For<ICommunicationService>());
        _language = new LanguageViewModel();
        _about = new AboutViewModel();
        _errors = new ErrorsAndAlarmsViewModel();

        _vm = new ToolWindowsViewModel(_windows, _connection, _language, _about, _errors);
    }

    [Fact]
    public async Task OpenConnectionSettingsCommand_ShowsConnectionDialog()
    {
        await _vm.OpenConnectionSettingsCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_connection);
    }

    [Fact]
    public async Task OpenLanguageCommand_ShowsLanguageDialog()
    {
        await _vm.OpenLanguageCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_language);
    }

    [Fact]
    public async Task OpenAboutCommand_ShowsAboutDialog()
    {
        await _vm.OpenAboutCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_about);
    }

    [Fact]
    public async Task OpenErrorsAndAlarmsCommand_ShowsErrorsDialog()
    {
        await _vm.OpenErrorsAndAlarmsCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_errors);
    }

    [Fact]
    public void ExitCommand_RequestsShutdown()
    {
        _vm.ExitCommand.Execute(null);

        _windows.Received(1).Shutdown();
    }

    [Fact]
    public void OpenWikiCommand_OpensProjectWiki()
    {
        var urls = Substitute.For<IUrlService>();
        var vm = new ToolWindowsViewModel(
            _windows, _connection, _language, _about, _errors, urls);

        vm.OpenWikiCommand.Execute(null);

        urls.Received(1).Open(ToolWindowsViewModel.WikiUrl);
    }

    [Fact]
    public void OpenWikiCommand_WithoutUrlService_DoesNotThrow()
    {
        // _vm was built without an IUrlService (it is an optional dependency).
        _vm.Invoking(v => v.OpenWikiCommand.Execute(null)).Should().NotThrow();
    }

    [Fact]
    public void NullWindowService_Show_DoesNotThrow()
    {
        var nullService = new NullWindowService();

        nullService.Invoking(s => s.Show(new AboutViewModel()))
                   .Should().NotThrow();
    }

    [Fact]
    public async Task NullWindowService_ShowDialogAsync_DoesNotThrow()
    {
        var nullService = new NullWindowService();

        await nullService.Awaiting(s => s.ShowDialogAsync(new AboutViewModel()))
                         .Should().NotThrowAsync();
    }

    [Fact]
    public void AboutViewModel_IsClosableDialog_AndRaisesOnClose()
    {
        var about = new AboutViewModel();
        bool closed = false;
        ((IClosableDialog)about).OnClose = () => closed = true;

        about.CloseCommand.Execute(null);

        closed.Should().BeTrue();
    }

    [Fact]
    public void ErrorsAndAlarmsViewModel_IsClosableDialog_AndRaisesOnClose()
    {
        var errors = new ErrorsAndAlarmsViewModel();
        bool closed = false;
        ((IClosableDialog)errors).OnClose = () => closed = true;

        errors.CloseCommand.Execute(null);

        closed.Should().BeTrue();
    }
}