/*
 * IThemeService.cs - part of ioSender UI library
 *
 * v0.02 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Applies the light/dark theme to the running application, and reports which variant that is.
/// Implemented per UI framework so that ViewModels stay framework-agnostic.
/// </summary>
/// <remarks>
/// What a theme cannot reach is anything that paints its own pixels: the toolpath viewer draws the
/// path, the grid and the readout in code rather than from resource dictionaries, so it is told the
/// variant through <see cref="Changed"/> and keeps drawing in the other palette.
/// </remarks>
public interface IThemeService
{
    /// <summary>True while the dark variant is the active one.</summary>
    bool IsDark { get; }

    /// <summary>Raised after the variant changed, so anything drawing in code can follow it.</summary>
    event EventHandler? Changed;

    /// <summary>Apply the requested theme immediately.</summary>
    /// <param name="isDark">True for the dark variant, false for light.</param>
    void Apply(bool isDark);
}
