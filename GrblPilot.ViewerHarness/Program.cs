/*
 * Program.cs - part of the GrblPilot viewer harness
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Avalonia;

namespace GrblPilot.ViewerHarness;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>Same platform setup as the production app, so the harness draws the same way.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<HarnessApp>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
