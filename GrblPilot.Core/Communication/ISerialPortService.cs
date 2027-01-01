/*
 * ISerialPortService.cs - part of GrblPilot Core library
 *
 * Service contract for enumerating available serial ports and probing the optional
 * GrblHAL $300 controller name on each port.
 */

namespace GrblPilot.Core.Communication;

/// <summary>
/// Represents a selectable serial port and its optional GrblHAL <c>$300</c> controller name.
/// </summary>
public sealed record SerialPortOption(string PortName, string? ControllerName = null)
{
    /// <summary>
    /// Text shown in the port dropdown: <c>COM3</c>, or <c>COM3 (ControllerName)</c> when known.
    /// </summary>
    public string DisplayName =>
        string.IsNullOrWhiteSpace(ControllerName)
            ? PortName
            : $"{PortName} ({ControllerName.Trim()})";

    public override string ToString() => DisplayName;
}

/// <summary>
/// Enumerates currently available serial ports and optionally queries their <c>$300</c> controller name.
/// </summary>
public interface ISerialPortService
{
    /// <summary>
    /// Returns the currently available serial port names, sorted naturally (e.g. COM1, COM2, COM10).
    /// </summary>
    IReadOnlyList<string> GetAvailablePortNames();

    /// <summary>
    /// Attempts to query <c>$300</c> (Controller name) on the given serial port.
    /// Returns <c>null</c> if the port cannot be opened, does not respond, or has no <c>$300</c> value.
    /// </summary>
    Task<string?> TryReadControllerNameAsync(
        string portName,
        int baudRate,
        CancellationToken ct = default);
}

/// <summary>
/// Pure parsing and sorting helpers for serial port lists and GrblHAL <c>$300</c> responses.
/// </summary>
public static class SerialPortHelpers
{
    /// <summary>
    /// Extracts the controller name from a GrblHAL response line matching <c>$300=&lt;value&gt;</c>.
    /// Returns <c>null</c> when the line is not a <c>$300</c> assignment or the value is empty.
    /// </summary>
    public static string? ParseControllerName(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;

        string trimmed = line.Trim();
        if (!trimmed.StartsWith("$300=", StringComparison.Ordinal))
            return null;

        string value = trimmed[5..].Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// Deduplicates and sorts port names naturally so <c>COM2</c> comes before <c>COM10</c>.
    /// </summary>
    public static IReadOnlyList<string> NormalizeAndSortPortNames(IEnumerable<string> rawNames)
    {
        return rawNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetSortKey)
            .ToArray();
    }

    private static (int Group, int Number, string Name) GetSortKey(string portName)
    {
        if (portName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(portName[3..], out int comNumber))
        {
            return (0, comNumber, portName.ToUpperInvariant());
        }

        return (1, 0, portName.ToUpperInvariant());
    }
}
