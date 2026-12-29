/*
 * ProductionServiceGuard.cs - part of GrblPilot App (WPF)
 *
 * Ensures the WPF production host replaced the UI layer's silent Null*Service
 * defaults with real implementations, turning a missing DI registration into an
 * immediate failure instead of a button that quietly does nothing.
 */

using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.App.Services;

/// <summary>
/// Startup guard for the production composition root.
/// </summary>
public static class ProductionServiceGuard
{
    /// <summary>
    /// Verifies that framework-agnostic <c>Null*Service</c> fallbacks were overridden by the WPF
    /// host. Throws <see cref="InvalidOperationException"/> listing every missing override.
    /// </summary>
    public static void Verify(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var missing = new List<string>();

        if (services.GetService<IWindowService>() is null or NullWindowService)
            missing.Add(nameof(IWindowService));

        if (services.GetService<IClipboardService>() is null or NullClipboardService)
            missing.Add(nameof(IClipboardService));

        if (services.GetService<IFileDialogService>() is null or NullFileDialogService)
            missing.Add(nameof(IFileDialogService));

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                "Production host is missing real service registration(s) (fell back to Null*Service): " +
                string.Join(", ", missing));
        }
    }
}
