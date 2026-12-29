/*
 * AppConfigViewModel.cs - part of ioSender UI library
 *
 * Application configuration ViewModel: language, theme, default connection type.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Communication;
using GrblPilot.UI.Services;

using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Updates;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>
/// Manages application-level user preferences: language, theme, and default
/// connection stream type.  Settings are persisted through
/// <see cref="IAppConfigService"/>.
/// </summary>
public partial class AppConfigViewModel : ObservableObject, ISaveOnClose
{
    private readonly IAppConfigService _config;
    private readonly IThemeService? _theme;
    private readonly ILocalizationService? _localization;

    /// <summary>Portable GitHub updater and rollback ViewModel, when registered.</summary>
    public UpdatesViewModel? Updates { get; }

    /// <summary>Fail-safe STM32H743 firmware OTA updater ViewModel, when registered.</summary>
    public FirmwareUpdatesViewModel? FirmwareUpdates { get; }

    /// <summary>True when the updates module is registered.</summary>
    public bool HasUpdates => Updates is not null;

    /// <summary>True when the firmware updates module is registered.</summary>
    public bool HasFirmwareUpdates => FirmwareUpdates is not null;

    /// <summary>Cultures used when no localisation service is available.</summary>
    private static readonly string[] DefaultCultures = ["ko-KR", "en-US"];

    private readonly IReadOnlyList<LanguageOption> _languages;

    /// <summary>
    /// Languages the UI can actually display. Driven by
    /// <see cref="ILocalizationService.SupportedCultures"/> so the settings screen cannot
    /// offer a language the app has no strings for, and so the option order always matches
    /// the culture that <see cref="SelectedLanguageIndex"/> applies.
    /// </summary>
    public IReadOnlyList<LanguageOption> Languages => _languages;

    public AppConfigViewModel(
        IAppConfigService config,
        IThemeService? theme = null,
        ILocalizationService? localization = null,
        UpdatesViewModel? updates = null,
        FirmwareUpdatesViewModel? firmwareUpdates = null)
    {
        _config = config;
        _theme = theme;
        _localization = localization;
        Updates = updates;
        FirmwareUpdates = firmwareUpdates;

        // Built before LoadConfig so the restored language index can be applied.
        _languages = LanguageOption.FromCultures(localization?.SupportedCultures ?? DefaultCultures);
        LoadConfig();
    }

    // ── Bindable properties ─────────────────────────────

    /// <summary>Index into <see cref="Languages"/>.</summary>
    [ObservableProperty]
    private int _selectedLanguageIndex;

    /// <summary>True when the dark (or dark-variant) theme is active.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLightTheme))]
    private bool _isDarkTheme;

    /// <summary>True when the light theme is active. Inverse of <see cref="IsDarkTheme"/>.</summary>
    public bool IsLightTheme
    {
        get => !IsDarkTheme;
        set => IsDarkTheme = !value;
    }

    /// <summary>Default connection stream type for new connections.</summary>
    [ObservableProperty]
    private StreamType _defaultStreamType = StreamType.Serial;

    /// <summary>Default serial port name offered on the connection screen.</summary>
    [ObservableProperty]
    private string _defaultPort = "COM1";

    /// <summary>Selectable baud rates for the default serial connection.</summary>
    public IReadOnlyList<int> AvailableBaudRates { get; } =
        new[] { 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600 };

    /// <summary>Default baud rate for new serial connections.</summary>
    [ObservableProperty]
    private int _defaultBaudRate = 115200;

    /// <summary>Default jog feed rate in mm/min.</summary>
    [ObservableProperty]
    private double _defaultJogFeedRate = 1000;

    /// <summary>Jog step presets offered by the configuration screen (mm).</summary>
    public IReadOnlyList<double> JogStepPresets { get; } =
        new[] { 0.001, 0.01, 0.1, 1.0, 10.0 };

    /// <summary>Index into <see cref="JogStepPresets"/> for the default jog step.</summary>
    [ObservableProperty]
    private int _defaultJogStepIndex = 1;

    /// <summary>True when jogging moves a fixed step per click.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJogContinuousMode))]
    private bool _isJogStepMode = true;

    /// <summary>True when jogging runs continuously while the button is held.</summary>
    public bool IsJogContinuousMode
    {
        get => !IsJogStepMode;
        set => IsJogStepMode = !value;
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Persist the current selections to configuration storage immediately.
    /// </summary>
    [RelayCommand]
    private void SaveConfig()
    {
        _config.SetInt("AppConfig", "SelectedLanguageIndex", SelectedLanguageIndex);
        _config.SetBool("AppConfig", "IsDarkTheme", IsDarkTheme);
        _config.SetString("AppConfig", "DefaultStreamType", DefaultStreamType.ToString());
        _config.SetString("AppConfig", "DefaultPort", DefaultPort);
        _config.SetInt("AppConfig", "DefaultBaudRate", DefaultBaudRate);
        _config.SetInt("AppConfig", "DefaultJogFeedRate", (int)DefaultJogFeedRate);
        _config.SetInt("AppConfig", "DefaultJogStepIndex", DefaultJogStepIndex);
        _config.SetBool("AppConfig", "IsJogStepMode", IsJogStepMode);
        _config.Save();
    }

    /// <inheritdoc />
    public void Save() => SaveConfig();

    // ── Internal load / change handlers ─────────────────

    /// <summary>
    /// Populate properties from persisted configuration on startup.
    /// </summary>
    private void LoadConfig()
    {
        SelectedLanguageIndex = _config.GetInt("AppConfig", "SelectedLanguageIndex", 0);
        IsDarkTheme = _config.GetBool("AppConfig", "IsDarkTheme", true);

        string streamTypeStr = _config.GetString("AppConfig", "DefaultStreamType",
            nameof(StreamType.Serial));
        if (Enum.TryParse<StreamType>(streamTypeStr, out var parsed))
            DefaultStreamType = parsed;

        DefaultPort = _config.GetString("AppConfig", "DefaultPort", "COM1");
        DefaultBaudRate = _config.GetInt("AppConfig", "DefaultBaudRate", 115200);
        DefaultJogFeedRate = _config.GetInt("AppConfig", "DefaultJogFeedRate", 1000);
        DefaultJogStepIndex = _config.GetInt("AppConfig", "DefaultJogStepIndex", 1);
        IsJogStepMode = _config.GetBool("AppConfig", "IsJogStepMode", true);
    }

    /// <summary>
    /// React to language index changes by switching the UI culture immediately.
    /// </summary>
    partial void OnSelectedLanguageIndexChanged(int value)
    {
        if (value >= 0 && value < _languages.Count)
            _localization?.Apply(_languages[value].Code);
    }

    /// <summary>
    /// React to theme changes (e.g. toggle application-wide theme).
    /// </summary>
    partial void OnIsDarkThemeChanged(bool value)
    {
        _theme?.Apply(value);
    }

    /// <summary>
    /// The theme radios are display only: clicking one runs this instead of writing back through the
    /// binding.
    /// </summary>
    /// <remarks>
    /// Measured defect (D1): with a two-way <c>IsChecked</c> binding, WPF's radio-group housekeeping —
    /// unchecking the other radio in the group — travelled back through the binding and undid the
    /// setting. The stack was
    /// <c>RadioButton.UpdateRadioButtonGroup → BindingExpression.UpdateSource → set_IsDarkTheme(false)</c>,
    /// so a view being realised could switch the theme (and the jog-mode pair had the same shape).
    /// </remarks>
    [RelayCommand]
    private void UseDarkTheme()
    {
        IsDarkTheme = true;
        _theme?.Apply(true);
        SaveConfig();
    }

    /// <summary>Applies the light theme (see <see cref="UseDarkTheme"/>).</summary>
    [RelayCommand]
    private void UseLightTheme()
    {
        IsDarkTheme = false;
        _theme?.Apply(false);
        SaveConfig();
    }

    /// <summary>Applies the step jog mode (see <see cref="UseDarkTheme"/>).</summary>
    [RelayCommand]
    private void UseJogStepMode() => IsJogStepMode = true;

    /// <summary>Applies the continuous jog mode (see <see cref="UseDarkTheme"/>).</summary>
    [RelayCommand]
    private void UseJogContinuousMode() => IsJogStepMode = false;

    /// <summary>
    /// React to default stream type changes.
    /// </summary>
    partial void OnDefaultStreamTypeChanged(StreamType value)
    {
        // Hook point: notify ConnectionViewModel of the new default.
    }
}

// ── Configuration service abstraction ───────────────────

/// <summary>
/// Minimal abstraction over application-configuration persistence.
/// Implement with <see cref="Microsoft.Extensions.Configuration.IConfiguration"/>,
/// a JSON / XML file, or the Windows registry as needed.
/// </summary>
public interface IAppConfigService
{
    /// <summary>Read a string value, returning <paramref name="defaultValue"/> when
    /// the key is missing.</summary>
    string GetString(string section, string key, string defaultValue = "");

    /// <summary>Read a 32-bit integer value.</summary>
    int GetInt(string section, string key, int defaultValue = 0);

    /// <summary>Read a boolean value.</summary>
    bool GetBool(string section, string key, bool defaultValue = false);

    /// <summary>Write a string value.</summary>
    void SetString(string section, string key, string value);

    /// <summary>Write a 32-bit integer value.</summary>
    void SetInt(string section, string key, int value);

    /// <summary>Write a boolean value.</summary>
    void SetBool(string section, string key, bool value);

    /// <summary>Read a floating point value. Stored with the invariant culture, so a
    /// configuration file moves between locales unchanged.</summary>
    double GetDouble(string section, string key, double defaultValue = 0d);

    /// <summary>Write a floating point value.</summary>
    void SetDouble(string section, string key, double value);

    /// <summary>Read an unsigned 32-bit value (colours are stored as ARGB).</summary>
    uint GetUInt(string section, string key, uint defaultValue = 0u);

    /// <summary>Write an unsigned 32-bit value.</summary>
    void SetUInt(string section, string key, uint value);

    /// <summary>Persist all pending changes to backing storage.</summary>
    void Save();
}
