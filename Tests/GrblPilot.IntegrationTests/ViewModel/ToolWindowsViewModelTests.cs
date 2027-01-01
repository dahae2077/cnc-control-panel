using GrblPilot.Infrastructure;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.ToolWindows;
using GrblPilot.UI.Shell;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for the application menu (<c>ToolWindowsViewModel</c>, now part of the shell): each command
/// must hand the matching ViewModel — resolved from the shell's feature set — to the injected
/// <c>IWindowService</c>, and nothing else.
/// </summary>
public class ToolWindowsViewModelTests
{
    private readonly IWindowService _windows = Substitute.For<IWindowService>();
    private readonly ConnectionViewModel _connection;
    private readonly LanguageViewModel _language;
    private readonly SettingsViewModel _settings;
    private readonly AppConfigViewModel _appConfig;
    private readonly AboutViewModel _about;
    private readonly IShellFeatures _features;
    private readonly ToolWindowsViewModel _vm;

    public ToolWindowsViewModelTests()
    {
        _connection = new ConnectionViewModel(Substitute.For<ICommunicationService>());
        _language = new LanguageViewModel();
        _settings = new SettingsViewModel(Substitute.For<IControllerSettings>(),
            Substitute.For<ICommunicationService>());
        _appConfig = new AppConfigViewModel(Substitute.For<IAppConfigService>());
        _about = new AboutViewModel();

        var services = new ServiceCollection();
        services.AddSingleton(_connection);
        services.AddSingleton(_language);
        services.AddSingleton(_settings);
        services.AddSingleton(_appConfig);
        services.AddSingleton(_about);
        _features = new ShellFeatures(services.BuildServiceProvider());

        _vm = new ToolWindowsViewModel(_windows, _features);
    }

    [Fact]
    public void OpenConnectionSettingsCommand_CanExecuteTracksConnectionState()
    {
        int notifications = 0;
        _vm.OpenConnectionSettingsCommand.CanExecuteChanged += (_, _) => notifications++;

        _vm.OpenConnectionSettingsCommand.CanExecute(null).Should().BeTrue();

        _connection.ConnectionState = ConnectionDialogState.Connected;
        _vm.OpenConnectionSettingsCommand.CanExecute(null).Should().BeFalse();
        _connection.DisconnectCommand.CanExecute(null).Should().BeTrue();
        _connection.ConnectCommand.CanExecute(null).Should().BeFalse();
        notifications.Should().BeGreaterThan(0);

        _connection.ConnectionState = ConnectionDialogState.Disconnected;
        _vm.OpenConnectionSettingsCommand.CanExecute(null).Should().BeTrue();
        _connection.DisconnectCommand.CanExecute(null).Should().BeFalse();
        _connection.ConnectCommand.CanExecute(null).Should().BeTrue();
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
    public async Task OpenSettingsCommand_ShowsControllerSettingsDialog()
    {
        await _vm.OpenSettingsCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_settings);
    }

    [Fact]
    public async Task OpenAppConfigCommand_ShowsApplicationSettingsDialog()
    {
        await _vm.OpenAppConfigCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_appConfig);
    }

    [Fact]
    public async Task OpenAboutCommand_ShowsAboutDialog()
    {
        await _vm.OpenAboutCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowDialogAsync(_about);
    }

    [Fact]
    public void ExitCommand_RequestsShutdown()
    {
        _vm.ExitCommand.Execute(null);

        _windows.Received(1).Shutdown();
    }

    [Fact]
    public void OpenUserManualCommand_OpensUserManual()
    {
        var urls = Substitute.For<IUrlService>();
        var vm = new ToolWindowsViewModel(_windows, _features, urls);

        vm.OpenUserManualCommand.Execute(null);

        urls.Received(1).Open(ToolWindowsViewModel.UserManualUrl);
    }

    [Fact]
    public void OpenUserManualCommand_WithoutUrlService_DoesNotThrow()
    {
        // _vm was built without an IUrlService (it is an optional dependency).
        _vm.Invoking(v => v.OpenUserManualCommand.Execute(null)).Should().NotThrow();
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
}
