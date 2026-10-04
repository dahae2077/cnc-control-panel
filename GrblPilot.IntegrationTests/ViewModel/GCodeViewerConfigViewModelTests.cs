using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The viewer's settings panel has to remember what the user chose: the options were exposed
/// but nothing persisted them.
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
        config.CutMotionColor = 0xFF00FF00;

        // A new session over the same storage, as the app does on the next start.
        var restored = new GCodeViewerConfig();
        _ = new GCodeViewerConfigViewModel(restored, storage);

        restored.ShowGrid.Should().BeFalse();
        restored.RenderExecuted.Should().BeTrue();
        restored.ViewMode.Should().Be(ViewerCamera.ModeXZ);
        restored.CutMotionColor.Should().Be(0xFF00FF00u);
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
        config.CutMotionColor.Should().Be(defaults.CutMotionColor);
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
}
