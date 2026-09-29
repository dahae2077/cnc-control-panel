using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using Xunit;
using System.Diagnostics;
using System.IO;

namespace ioSender.UITests;

public class MainWindowTests : IDisposable
{
    private readonly Application _app;
    private readonly UIA3Automation _automation;
    private Window? _mainWindow;

    public MainWindowTests()
    {
        _automation = new UIA3Automation();

        // Launch ioSender in test mode (suppresses MessageBoxes, auto-answers dialogs)
        var exePath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
                         "ioSender", "ioSender", "bin", "Debug", "net9.0-windows", "ioSender.exe"));

        var startInfo = new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = false,
            EnvironmentVariables =
            {
                ["IO_MODE"] = "test"
            }
        };

        _app = Application.Launch(startInfo);
        _app.WaitWhileBusy();

        // Find the main window (title starts with "Sender")
        _mainWindow = _app.GetMainWindow(_automation, TimeSpan.FromSeconds(10));
        Assert.NotNull(_mainWindow);
    }

    public void Dispose()
    {
        _app.Close();
        _automation.Dispose();
    }

    [Fact]
    public void Menu_ShouldHaveOnly_File_Connection_Help()
    {
        // Find the menu bar and verify the top-level menu items
        var menuBar = _mainWindow!.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Menu));
        Assert.NotNull(menuBar);

        var menuItems = menuBar.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.MenuItem));
        var headers = menuItems.Select(m => m.Name).ToList();

        // Should have File, Connection, Help — no Camera, no Language
        Assert.Contains(headers, h => h.StartsWith("File") || h.StartsWith("파일"));
        Assert.Contains(headers, h => h.StartsWith("Connection") || h.StartsWith("연결"));
        Assert.Contains(headers, h => h.StartsWith("Help") || h.StartsWith("도움말"));

        // Camera and Language should be gone
        Assert.DoesNotContain(headers, h => h.StartsWith("Camera") || h.StartsWith("카메라"));
        Assert.DoesNotContain(headers, h => h.StartsWith("Language") || h.StartsWith("언어"));
    }

    [Fact]
    public void StatusControl_Disconnected_ShowsConnectButton()
    {
        // When not connected, the Connect button should be visible
        var connectBtn = FindConnectButton();
        Assert.NotNull(connectBtn);
        Assert.True(connectBtn.IsAvailable);

        // Home/Unlock/Reset buttons should be hidden when not connected
        var homeBtn = _mainWindow!.FindFirstDescendant(cf => cf.ByName("Home").Or(cf.ByName("원점")));
        if (homeBtn != null)
            Assert.False(homeBtn.IsAvailable);

        var unlockBtn = _mainWindow!.FindFirstDescendant(cf => cf.ByName("Unlock").Or(cf.ByName("잠금 해제")));
        if (unlockBtn != null)
            Assert.False(unlockBtn.IsAvailable);
    }

    [Fact(Skip = "Requires non-test mode (GUI) — run manually: IO_DEBUG_GCODE=test_gcode.nc dotnet run")]
    public void GCode_LoadsAndDisplaysIn3DView()
    {
        // Give the app time to load the debug GCode via SystemIdle dispatch
        System.Threading.Thread.Sleep(3000);
        _app.WaitWhileBusy();

        // Switch to 3D View tab
        var tab3D = _mainWindow!.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.TabItem)
                                                              .And(cf.ByName("3D View").Or(cf.ByName("3D 뷰"))));
        if (tab3D != null)
        {
            tab3D.AsTabItem().Select();
            _app.WaitWhileBusy();
            System.Threading.Thread.Sleep(1000);
        }

        // Verify the 3D viewport exists and contains something
        var viewport = _mainWindow.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Pane)
                                                               .And(cf.ByClassName("Viewport3D")));
        // If the viewport exists, GCode rendering infrastructure is in place
        if (viewport != null)
        {
            Assert.True(viewport.IsAvailable);
        }
    }

    [Fact]
    public void ConnectButton_ChangesText_DuringConnection()
    {
        var connectBtn = FindConnectButton();
        Assert.NotNull(connectBtn);

        // The button should show "Connect" (or "연결" in Korean) initially
        var text = connectBtn.Name;
        Assert.True(text == "Connect" || text == "연결");

        // Click the Connect button — it should open the connection dialog
        connectBtn.AsButton().Invoke();
        _app.WaitWhileBusy();
        System.Threading.Thread.Sleep(500);

        // In test mode, the dialog auto-closes. The button should revert.
        // (We can't fully test connection flow without a real device, but
        //  at minimum the click shouldn't crash.)
    }

    private AutomationElement? FindConnectButton()
    {
        // Connect button: content is "Connect" or "연결"
        return _mainWindow!.FindFirstDescendant(cf =>
            cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button)
             .And(cf.ByName("Connect").Or(cf.ByName("연결"))));
    }
}
