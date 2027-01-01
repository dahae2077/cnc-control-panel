/*
 * DiagnosticReportBundle.cs - part of GrblPilot Core library
 *
 * Unified firmware + control-panel diagnostic bundle used for both manual
 * $DIAG exports and unhandled application exception reporting.
 */

using System.Text;
using System.Text.RegularExpressions;

namespace GrblPilot.Core.Diagnostics;

public enum DiagnosticReportSource
{
    Firmware,
    App,
    Combined
}

public sealed partial class DiagnosticReportBundle
{
    public DiagnosticReportSource Source { get; set; } = DiagnosticReportSource.Combined;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string Title { get; set; } = "통합 진단 리포트";
    public string Summary { get; set; } = string.Empty;

    public string AppVersion { get; set; } = string.Empty;
    public string OsVersion { get; set; } = string.Empty;
    public string? UnhandledExceptionText { get; set; }
    public IReadOnlyList<string> AppLogEntries { get; set; } = Array.Empty<string>();

    public bool ControllerConnected { get; set; }
    public string? FirmwareBuildInfo { get; set; }
    public string? FirmwareSettings { get; set; }
    public string? FirmwareDiag { get; set; }
    public string? FirmwareCollectError { get; set; }

    public string UserNote { get; set; } = string.Empty;
    public bool UserConsent { get; set; }

    public string SourceLabel => Source switch
    {
        DiagnosticReportSource.Firmware => "펌웨어 진단",
        DiagnosticReportSource.App => "제어 프로그램 오류",
        _ => "펌웨어 + 제어 프로그램 통합"
    };

    public bool HasAbnormalFirmwareReset() => HasAbnormalFirmwareReset(FirmwareDiag);

    public static bool HasAbnormalFirmwareReset(string? firmwareDiag)
    {
        if (string.IsNullOrWhiteSpace(firmwareDiag))
            return false;

        Match m = DiagHeaderRegex().Match(firmwareDiag);
        if (!m.Success)
            return false;

        string header = m.Groups[1].Value;
        int iwdg = ParseIntField(header, "IWDG");
        int fault = ParseIntField(header, "FAULT");
        string rst = ParseStringField(header, "RST");

        return iwdg > 0
            || fault > 0
            || rst.Contains("IWDG", StringComparison.OrdinalIgnoreCase)
            || rst.Contains("WWDG", StringComparison.OrdinalIgnoreCase);
    }

    public string BuildTextReport()
    {
        var sb = new StringBuilder(4096);
        sb.AppendLine("=== GrblPilot / cnc-controller-6x 진단 리포트 ===");
        sb.AppendLine($"CreatedAt : {CreatedAt:yyyy-MM-dd HH:mm:ss.fff}");
        sb.AppendLine($"Source    : {Source} ({SourceLabel})");
        sb.AppendLine($"Title     : {Title}");
        if (!string.IsNullOrWhiteSpace(Summary))
            sb.AppendLine($"Summary   : {Summary}");
        sb.AppendLine($"AppVersion: {AppVersion}");
        sb.AppendLine($"OS        : {OsVersion}");
        sb.AppendLine($"Connected : {ControllerConnected}");
        sb.AppendLine($"Consent   : {UserConsent}");

        if (!string.IsNullOrWhiteSpace(UserNote))
        {
            sb.AppendLine();
            sb.AppendLine("[USER NOTE]");
            sb.AppendLine(UserNote.Trim());
        }

        if (!string.IsNullOrWhiteSpace(UnhandledExceptionText))
        {
            sb.AppendLine();
            sb.AppendLine("[APP UNHANDLED EXCEPTION]");
            sb.AppendLine(UnhandledExceptionText.Trim());
        }

        sb.AppendLine();
        sb.AppendLine("[FIRMWARE]");
        if (!ControllerConnected)
        {
            sb.AppendLine("(컨트롤러 미연결)");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(FirmwareCollectError))
                sb.AppendLine($"CollectError: {FirmwareCollectError}");
            if (!string.IsNullOrWhiteSpace(FirmwareBuildInfo))
            {
                sb.AppendLine("--- $I ---");
                sb.AppendLine(FirmwareBuildInfo.Trim());
            }
            if (!string.IsNullOrWhiteSpace(FirmwareDiag))
            {
                sb.AppendLine("--- $DIAG ---");
                sb.AppendLine(FirmwareDiag.Trim());
            }
            if (!string.IsNullOrWhiteSpace(FirmwareSettings))
            {
                sb.AppendLine("--- $$ ---");
                sb.AppendLine(FirmwareSettings.Trim());
            }
        }

        sb.AppendLine();
        sb.AppendLine($"[APP LOG] ({AppLogEntries.Count} entries)");
        int start = Math.Max(0, AppLogEntries.Count - 150);
        for (int i = start; i < AppLogEntries.Count; i++)
            sb.AppendLine(AppLogEntries[i]);

        return sb.ToString();
    }

    private static int ParseIntField(string header, string key)
    {
        Match m = Regex.Match(header, $@"(?:^|\|){Regex.Escape(key)}=(-?\d+)(?:\||$)");
        return m.Success && int.TryParse(m.Groups[1].Value, out int v) ? v : 0;
    }

    private static string ParseStringField(string header, string key)
    {
        Match m = Regex.Match(header, $@"(?:^|\|){Regex.Escape(key)}=([^|]+)(?:\||$)");
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    [GeneratedRegex(@"\[DIAG:([^\]]*VER=[^\]]+)\]")]
    private static partial Regex DiagHeaderRegex();
}
