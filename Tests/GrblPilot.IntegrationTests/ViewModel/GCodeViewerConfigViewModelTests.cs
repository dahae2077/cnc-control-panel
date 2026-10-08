using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The viewer's settings panel has to remember what the user chose: the options were exposed
/// but nothing persisted them. Its colours are not among them — the theme decides those.
/// </summary>
public class GCodeViewerConfigViewModelTests
{
    /// <summary>A config service that stores a real dictionary, like the JSON-backed one.</summary>
    private sealed class InMemoryConfigService : IAppConfigService
    {
        private readonly Dictionary<string, string> _values = new();

        public string GetString(string section, string key, string defaultValue = "") =>
            _values.TryGetValue($"{section}.{key}", out string? value) ? value : defaultValue;

        public int GetInt(string section, string key, int defaultValue = 0) =>
            int.TryParse(GetString(section, key), out int value) ? value : defaultValue;

        public bool GetBool(string section, string key, bool defaultValue = false) =>
            bool.TryParse(GetString(section, key), out bool value) ? value : defaultValue;

        public double GetDouble(string section, string key, double defaultValue = 0d) =>
            double.TryParse(GetString(section, key), out double value) ? value : defaultValue;

        public uint GetUInt(string section, string key, uint defaultValue = 0u) =>
            uint.TryParse(GetString(section, key), out uint value) ? value : defaultValue;

        public void SetString(string section, string key, string value) =>
            _values[$"{section}.{key}"] = value;

        public void SetInt(string section, string key, int value) =>
            SetString(section, key, value.ToString());

        public void SetBool(string section, string key, bool value) =>
            SetString(section, key, value.ToString());

        public void SetDouble(string section, string key, double value) =>
            SetString(section, key, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        public void SetUInt(string section, string key, uint value) =>
            SetString(section, key, value.ToString());

        public void Save()
        {
            // Nothing to flush: the values are kept in memory for the test.
        }
    }

    [Fact]
    public void SettingsSurvive_ARestart()
    {
        var storage = new InMemoryConfigService();
        var config = new GCodeViewerConfig();
        _ = new GCodeViewerConfigViewModel(config, storage);

        config.ShowGrid = false;
        config.RenderExecuted = true;
        config.ViewMode = ViewerCamera.ModeXZ;
        config.SliceEnabled = true;
        config.SliceAxis = 1;
        config.SlicePosition = -2.5;
        config.SliceKeepAbove = false;

        // A new session over the same storage, as the app does on the next start.
        var restored = new GCodeViewerConfig();
        _ = new GCodeViewerConfigViewModel(restored, storage);

        restored.ShowGrid.Should().BeFalse();
        restored.RenderExecuted.Should().BeTrue();
        restored.ViewMode.Should().Be(ViewerCamera.ModeXZ);
        restored.SliceEnabled.Should().BeTrue();
        restored.SliceAxis.Should().Be(1);
        restored.SlicePosition.Should().Be(-2.5);
        restored.SliceKeepAbove.Should().BeFalse();
    }

    [Fact]
    public void DefaultsAreKept_WhenNothingWasStoredYet()
    {
        var config = new GCodeViewerConfig();
        var defaults = new GCodeViewerConfig();

        _ = new GCodeViewerConfigViewModel(config, new InMemoryConfigService());

        config.ShowGrid.Should().Be(defaults.ShowGrid);
        config.ArcResolution.Should().Be(defaults.ArcResolution);
        config.MinDistance.Should().Be(defaults.MinDistance);
    }

    [Fact]
    public void CameraState_IsStoredToo()
    {
        var storage = new InMemoryConfigService();
        var config = new GCodeViewerConfig();
        _ = new GCodeViewerConfigViewModel(config, storage);

        config.CameraPosX = 12.5;
        config.CameraLookDirZ = -100d;

        var restored = new GCodeViewerConfig();
        _ = new GCodeViewerConfigViewModel(restored, storage);

        restored.CameraPosX.Should().Be(12.5);
        restored.CameraLookDirZ.Should().Be(-100d);
    }

    [Fact]
    public void ThePalettePaintsEveryColourTheRendererReads()
    {
        // The theme decides the viewer's colours, so this is the whole of that contract: every colour
        // the renderer reads, and the background it is drawn on, come from the set.
        var config = new GCodeViewerConfig();

        GCodeViewerPalette.For(isDark: true).ApplyTo(config);

        config.BlackBackground.Should().BeTrue();
        config.CutMotionColor.Should().Be(GCodeViewerPalette.Dark.CutMotion);
        config.RapidMotionColor.Should().Be(GCodeViewerPalette.Dark.RapidMotion);
        config.RetractMotionColor.Should().Be(GCodeViewerPalette.Dark.RetractMotion);
        config.ToolOriginColor.Should().Be(GCodeViewerPalette.Dark.ToolOrigin);
        config.GridColor.Should().Be(GCodeViewerPalette.Dark.Grid);
        config.HighlightColor.Should().Be(GCodeViewerPalette.Dark.Highlight);
        config.OverrunMotionColor.Should().Be(GCodeViewerPalette.Dark.OverrunMotion);

        GCodeViewerPalette.For(isDark: false).ApplyTo(config);

        config.BlackBackground.Should().BeFalse();
        config.CutMotionColor.Should().Be(GCodeViewerPalette.Light.CutMotion);
        config.RapidMotionColor.Should().Be(GCodeViewerPalette.Light.RapidMotion);
        config.RetractMotionColor.Should().Be(GCodeViewerPalette.Light.RetractMotion);
        config.ToolOriginColor.Should().Be(GCodeViewerPalette.Light.ToolOrigin);
        config.GridColor.Should().Be(GCodeViewerPalette.Light.Grid);
        config.HighlightColor.Should().Be(GCodeViewerPalette.Light.Highlight);
        config.OverrunMotionColor.Should().Be(GCodeViewerPalette.Light.OverrunMotion);
    }

    [Fact]
    public void TheLightPaletteIsReadableOnALightViewer()
    {
        // The colours the viewer had were chosen for a dark background; the light set has to be dark
        // enough to read on a light one, or the theme switch only moves the problem.
        foreach ((string name, uint colour) in new[]
                 {
                     ("cut", GCodeViewerPalette.Light.CutMotion),
                     ("rapid", GCodeViewerPalette.Light.RapidMotion),
                     ("retract", GCodeViewerPalette.Light.RetractMotion),
                     ("tool", GCodeViewerPalette.Light.ToolOrigin),
                     ("highlight", GCodeViewerPalette.Light.Highlight),
                     ("overrun", GCodeViewerPalette.Light.OverrunMotion)
                 })
        {
            Luminance(colour).Should().BeLessThan(0.5, $"the {name} colour must read on a light viewer");
        }

        GCodeViewerPalette.Dark.BlackBackground.Should().BeTrue();
        GCodeViewerPalette.Light.BlackBackground.Should().BeFalse();
    }

    /// <summary>Perceived brightness of a colour, 0 (black) to 1 (white).</summary>
    private static double Luminance(uint argb) =>
        (0.299d * ((argb >> 16) & 0xFF) + 0.587d * ((argb >> 8) & 0xFF) + 0.114d * (argb & 0xFF)) / 255d;
}
