/*
 * GCodeViewerPalette.cs - part of ioSender UI library
 *
 * v0.02 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The colours the toolpath viewer draws with, one set per application theme.
/// </summary>
/// <remarks>
/// <para>
/// The theme owns the viewer's colours: there is no colour picker, and a viewer left light inside a
/// dark application — with a near-white readout on it — is what this replaces. The viewer applies the
/// set for the active theme to its configuration (<see cref="GCodeViewerViewModel"/>), which is what
/// the renderer reads.
/// </para>
/// <para>
/// These are not the user's settings, so they are not loaded from storage and not saved back: the theme
/// decides them, and they are held on the config only because that is what the renderer reads. Dark is
/// the application's own default, so a viewer built before the theme has been applied to anything still
/// gets the colours the application opens with.
/// </para>
/// <para>
/// The dark set is the one the viewer has always drawn with; its colours were chosen for a dark
/// background. The light set is not the same numbers: a light pink rapid move and a near-white readout
/// both disappear against a light background, so the light set is darkened until it reads.
/// </para>
/// </remarks>
public sealed record GCodeViewerPalette(
    bool BlackBackground,
    uint CutMotion,
    uint RapidMotion,
    uint RetractMotion,
    uint ToolOrigin,
    uint Grid,
    uint Highlight,
    uint OverrunMotion)
{
    /// <summary>The set for a dark viewer: the colours the viewer has always used.</summary>
    public static GCodeViewerPalette Dark { get; } = new(
        BlackBackground: true,
        CutMotion: 0xFFFF0000,      // red
        RapidMotion: 0xFFFFB6C1,    // light pink
        RetractMotion: 0xFF008000,  // green
        ToolOrigin: 0xFF008000,     // green
        Grid: 0xFF808080,           // gray
        Highlight: 0xFFDC143C,      // crimson
        OverrunMotion: 0xFFFF3B30); // alarm red

    /// <summary>The set for a light viewer: the same roles, darkened until they read on it.</summary>
    public static GCodeViewerPalette Light { get; } = new(
        BlackBackground: false,
        CutMotion: 0xFFD32F2F,      // red
        RapidMotion: 0xFFC2185B,    // pink
        RetractMotion: 0xFF2E7D32,  // green
        ToolOrigin: 0xFF2E7D32,     // green
        Grid: 0xFFB0B0B0,           // gray
        Highlight: 0xFFB00020,      // crimson
        OverrunMotion: 0xFFB71C1C); // dark red

    /// <summary>The set that goes with the given theme variant.</summary>
    public static GCodeViewerPalette For(bool isDark) => isDark ? Dark : Light;

    /// <summary>Paint a viewer in the set the application's theme calls for.</summary>
    /// <param name="theme">The application's theme; null while there is none to follow.</param>
    /// <param name="config">The configuration the renderer reads.</param>
    public static void Apply(IThemeService? theme, IGCodeViewerConfig config) =>
        For(theme?.IsDark ?? true).ApplyTo(config);

    /// <summary>Paint a viewer configuration in this set, so the renderer draws in it.</summary>
    /// <param name="config">The configuration the renderer reads.</param>
    public void ApplyTo(IGCodeViewerConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        config.BlackBackground = BlackBackground;
        config.CutMotionColor = CutMotion;
        config.RapidMotionColor = RapidMotion;
        config.RetractMotionColor = RetractMotion;
        config.ToolOriginColor = ToolOrigin;
        config.GridColor = Grid;
        config.HighlightColor = Highlight;
        config.OverrunMotionColor = OverrunMotion;
    }
}
