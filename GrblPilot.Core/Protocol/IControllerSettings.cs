/*
 * IControllerSettings.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Protocol;

/// <summary>
/// Reading and writing a controller's settings, and asking it what it is.
/// </summary>
/// <remarks>
/// Split out from <see cref="IControllerProtocol"/> so a consumer that only reads settings (the
/// settings panel, the machine model, the calibration wizard) depends on the parser and not on the
/// command surface. How a protocol gets at its settings — Grbl's <c>$ES</c>/<c>$$</c>/<c>$EG</c>
/// exchanges — stays inside the implementation.
/// </remarks>
public interface IControllerSettings
{
    /// <summary>What the controller says it is, or null when it did not answer.</summary>
    Task<ControllerIdentity?> GetIdentityAsync(CancellationToken ct = default);

    /// <summary>
    /// Read the controller's settings. Asked once per link and shared: concurrent callers get the
    /// same answer.
    /// </summary>
    Task<IReadOnlyList<ControllerSetting>> LoadSettingsAsync(CancellationToken ct = default);

    /// <summary>Write one numeric setting back to the controller.</summary>
    Task SaveSettingAsync(int index, double value, CancellationToken ct = default);

    /// <summary>Write one text setting (such as controller name or IPv4 address) back to the controller.</summary>
    Task SaveSettingAsync(int index, string value, CancellationToken ct = default);

    /// <summary>
    /// Render the settings as the controller's own text format for export (Grbl's <c>$N=V</c>
    /// lines), so a caller can save and later import them without knowing the format.
    /// </summary>
    string ExportSettings(IEnumerable<ControllerSetting> settings, ControllerIdentity? identity);

    /// <summary>Parse settings back out of the text format produced by <see cref="ExportSettings"/>.</summary>
    List<ControllerSetting> ImportSettings(string text);
}
