/*
 * JsonMacroStore.cs - part of ioSender Infrastructure
 *
 * The operator's macros, kept in a JSON file of their own.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Macros;

namespace GrblPilot.Infrastructure.Macros;

/// <summary>
/// A macro set kept in a JSON file, written where the app keeps its own settings
/// (<c>%LOCALAPPDATA%\GrblPilot\macros.json</c>).
/// </summary>
/// <remarks>
/// <para>
/// A file of its own rather than a corner of the application's key/value configuration: a macro is a
/// name plus a body that may be several lines of GCode, which reads as one indented JSON object per
/// macro and as an unreadable quoted blob anywhere else. The operator can look at it and fix it by
/// hand, so the escaping is left relaxed — a Korean macro name stays a Korean macro name in the file
/// instead of a run of <c>\uXXXX</c>.
/// </para>
/// <para>
/// The treatments are the app's own, from its configuration file: a missing file is the normal state
/// of a fresh installation (not a failure, and not a message to anyone), and a file that cannot be
/// read is moved beside itself as <c>macros.json.invalid</c> rather than overwritten, so nothing the
/// operator wrote is thrown away to make the app start.
/// </para>
/// </remarks>
public sealed class JsonMacroStore : IMacroStore
{
    /// <summary>How the macros are written and read: indented, so a person can edit the file.</summary>
    private static readonly JsonSerializerOptions MacroJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _filePath;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly object _gate = new();

    /// <param name="diagnostics">Where a load or save problem is recorded; optional.</param>
    /// <param name="filePath">Optional path override (used by tests); the app's own file otherwise.</param>
    public JsonMacroStore(IDiagnosticsService? diagnostics = null, string? filePath = null)
    {
        _diagnostics = diagnostics;
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GrblPilot",
            "macros.json");
    }

    /// <summary>The file the macros are kept in — what the log and the status line name.</summary>
    public string FilePath => _filePath;

    /// <inheritdoc />
    public IReadOnlyList<Macro> Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_filePath))
            {
                // Nothing saved yet. A fresh installation has no macros, and that is not a fault.
                _diagnostics?.LogTrace($"No macro file at {_filePath}; the operator has none yet.");
                return [];
            }

            try
            {
                List<Macro>? macros =
                    JsonSerializer.Deserialize<List<Macro>>(File.ReadAllText(_filePath), MacroJson);

                return macros ?? [];
            }
            catch (Exception ex)
            {
                // Unreadable: the operator's macros are not replaced with nothing, they are kept where
                // they can be looked at (the same treatment the app's configuration file gets).
                _diagnostics?.LogWarning(
                    $"JsonMacroStore: '{_filePath}' could not be read ({ex.Message}); keeping it aside.");

                KeepFileAside();
                return [];
            }
        }
    }

    /// <inheritdoc />
    public void Save(IReadOnlyList<Macro> macros)
    {
        // A session-only macro is one the app brings with itself; it has no business in the operator's
        // file (see Macro.IsSession).
        List<Macro> persisted = [.. macros.Where(macro => !macro.IsSession)];

        lock (_gate)
        {
            var directory = Path.GetDirectoryName(_filePath);

            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(_filePath, JsonSerializer.Serialize(persisted, MacroJson));

            _diagnostics?.LogTrace(
                $"JsonMacroStore: saved {persisted.Count} macro(s) to {_filePath}.");
        }
    }

    /// <summary>Moves a file that could not be read next to itself, where it can be looked at.</summary>
    private void KeepFileAside()
    {
        try
        {
            if (File.Exists(_filePath))
                File.Move(_filePath, _filePath + ".invalid", overwrite: true);
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"JsonMacroStore: could not move aside '{_filePath}': {ex.Message}");
        }
    }
}
