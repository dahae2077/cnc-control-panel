/*
 * IThemeService.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Applies the light/dark theme to the running application.
/// Implemented per UI framework so that ViewModels stay framework-agnostic.
/// </summary>
public interface IThemeService
{
    /// <summary>Apply the requested theme immediately.</summary>
    /// <param name="isDark">True for the dark variant, false for light.</param>
    void Apply(bool isDark);
}