/*
 * WindowTitleTests.cs - part of GrblPilot integration tests
 *
 * The shell's window title: the app name while the controller is not connected, and the link that is
 * open (COM port or IP endpoint) while it is, so the operator can see which machine is being driven.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Shell;

namespace GrblPilot.IntegrationTests.Shell;

/// <summary>
/// Pins the window-title contract: a disconnected app shows its name alone, and a connected one also
/// shows the link it opened — <c>COM3</c> for serial, <c>host:port</c> for telnet / raw TCP — and goes
/// back to the bare name when the link drops.
/// </summary>
/// <remarks>
/// The link state is set on the connection ViewModel rather than raised through the communication
/// service: the composed shell answers <c>Connected</c> by asking the controller for its identity, and
/// a test that has no controller would sit in that wait instead of measuring the title.
/// </remarks>
public class WindowTitleTests
{
    private static (MainViewModel Main, ServiceProvider Provider) Create()
    {
        ServiceProvider provider = SharedComposition.Create().BuildServiceProvider();

        return (provider.GetRequiredService<MainViewModel>(), provider);
    }

    [Fact]
    public void Disconnected_ShowsTheAppNameAlone()
    {
        var (main, provider) = Create();
        using (provider)
        {
            main.WindowTitle.Should().Be("GrblPilot");
        }
    }

    [Theory]
    [InlineData("COM7")]
    [InlineData("192.168.1.50:23")]
    [InlineData("ws://192.168.1.50:81")]
    public void Connected_ShowsTheLinkTheOperatorOpened(string link)
    {
        var (main, provider) = Create();
        using (provider)
        {
            main.Connection.ConnectionString = link;

            main.Connection.ConnectionState = ConnectionDialogState.Connected;

            main.WindowTitle.Should().Be($"GrblPilot — {link}");
        }
    }

    [Fact]
    public void Disconnecting_GoesBackToTheAppName()
    {
        var (main, provider) = Create();
        using (provider)
        {
            main.Connection.ConnectionString = "COM7";
            main.Connection.ConnectionState = ConnectionDialogState.Connected;

            main.Connection.ConnectionState = ConnectionDialogState.Disconnected;

            main.WindowTitle.Should().Be("GrblPilot");
        }
    }

    [Fact]
    public void ASecondLink_ReplacesTheOneInTheTitle()
    {
        var (main, provider) = Create();
        using (provider)
        {
            main.Connection.ConnectionString = "COM3";
            main.Connection.ConnectionState = ConnectionDialogState.Connected;

            // The operator reconnects to a different machine without passing through "disconnected"
            // (the service raises it, the next connect raises Connected) — the title must follow.
            main.Connection.ConnectionString = "192.168.1.50:5000";

            main.WindowTitle.Should().Be("GrblPilot — 192.168.1.50:5000");
        }
    }

    [Fact]
    public void AnEmptyLink_LeavesTheAppNameAlone()
    {
        var (main, provider) = Create();
        using (provider)
        {
            main.Connection.ConnectionString = " ";
            main.Connection.ConnectionState = ConnectionDialogState.Connected;

            main.WindowTitle.Should().Be("GrblPilot");
        }
    }
}
