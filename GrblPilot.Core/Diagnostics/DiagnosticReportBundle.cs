/*
 * DiagnosticReportBundle.cs - part of GrblPilot Core library
 *
 * Unified firmware + control-panel diagnostic bundle used for both manual
 * $DIAG exports and unhandled application exception reporting.
 */

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GrblPilot.Core.Diagnostics;

public sealed record DiagnosticPackageEntry(
    string RelativePath,
    string Label,
    string Status,
    int ByteCount);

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
    public IReadOnlyList<string> CommTraceEntries { get; set; } = Array.Empty<string>();
    public string? ActiveJobInfo { get; set; }

    public bool ControllerConnected { get; set; }
    public string? FirmwareBuildInfo { get; set; }
    public string? FirmwareDiag { get; set; }
    public byte[]? FirmwareBlackboxBin { get; set; }
    public string? FirmwareSnapshot { get; set; }
    public string? FirmwareSettings { get; set; }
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

    public IReadOnlyList<DiagnosticPackageEntry> GetPackageEntries()
    {
        var items = new List<DiagnosticPackageEntry>();
        foreach ((string path, string label, byte[]? content, string emptyStatus) in EnumerateFiles())
        {
            if (content is null)
                items.Add(new DiagnosticPackageEntry(path, label, emptyStatus, 0));
            else
                items.Add(new DiagnosticPackageEntry(path, label, "포함됨", content.Length));
        }
        return items;
    }

    public string WriteZipArchive(string zipPath)
    {
        string? dir = Path.GetDirectoryName(zipPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var includedFiles = new List<string>();
        using var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);

        foreach ((string path, _, byte[]? content, _) in EnumerateFiles())
        {
            if (content is null)
                continue;
            WriteZipBytesEntry(zip, path, content);
            includedFiles.Add(path);
        }

        var manifest = new
        {
            createdAt = CreatedAt.ToString("O"),
            source = Source.ToString(),
            sourceLabel = SourceLabel,
            title = Title,
            summary = Summary,
            appVersion = AppVersion,
            osVersion = OsVersion,
            controllerConnected = ControllerConnected,
            abnormalFirmwareReset = HasAbnormalFirmwareReset(),
            userConsent = UserConsent,
            userNote = UserNote,
            firmwareCollectError = FirmwareCollectError,
            files = includedFiles
        };
        string manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        WriteZipBytesEntry(zip, "manifest.json", Encoding.UTF8.GetBytes(manifestJson));

        return zipPath;
    }

    public byte[]? GetEntryBytes(string relativePath)
    {
        foreach ((string path, _, byte[]? content, _) in EnumerateFiles())
        {
            if (string.Equals(path, relativePath, StringComparison.OrdinalIgnoreCase))
                return content;
        }
        return null;
    }

    public string? GetEntryContent(string relativePath)
    {
        byte[]? bytes = GetEntryBytes(relativePath);
        return bytes is null ? null : Encoding.UTF8.GetString(bytes);
    }

    private IEnumerable<(string Path, string Label, byte[]? Content, string EmptyStatus)> EnumerateFiles()
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        byte[]? ToBytes(string? s) => s is null ? null : utf8.GetBytes(s);

        yield return ("manifest.json", "메타데이터 (버전/OS/메모/동의)", ToBytes(BuildManifestPreview()), "생성됨");
        yield return ("app/exception.txt", "제어 프로그램 예외 (StackTrace)", ToBytes(UnhandledExceptionText), "없음");
        yield return ("app/app_log.txt", $"제어 프로그램 로그 ({AppLogEntries.Count}줄)",
            AppLogEntries.Count > 0 ? ToBytes(string.Join(Environment.NewLine, AppLogEntries)) : null, "없음");
        yield return ("app/comm_trace.txt", $"송수신 통신 로그 ({CommTraceEntries.Count}줄)",
            CommTraceEntries.Count > 0 ? ToBytes(string.Join(Environment.NewLine, CommTraceEntries)) : null, "없음");
        yield return ("app/active_job.txt", "현재 로드된 G-code / 라인 정보",
            ToBytes(ActiveJobInfo), "없음");
        yield return ("firmware/blackbox.bin", "펌웨어 내부 블랙박스 바이너리 ($DIAG=BIN)",
            ControllerConnected ? FirmwareBlackboxBin : null, ControllerConnected ? "수집 안됨" : "미연결");
        yield return ("firmware/diag.txt", "펌웨어 블랙박스 요약 ($DIAG)",
            ControllerConnected ? ToBytes(FirmwareDiag) : null, ControllerConnected ? "수집 안됨" : "미연결");
        yield return ("firmware/info.txt", "펌웨어 빌드 정보 ($I)",
            ControllerConnected ? ToBytes(FirmwareBuildInfo) : null, ControllerConnected ? "수집 안됨" : "미연결");
        yield return ("firmware/snapshot.txt", "펌웨어 상태 스냅샷 (?/$G/$#)",
            ControllerConnected ? ToBytes(FirmwareSnapshot) : null, ControllerConnected ? "수집 안됨" : "미연결");
        yield return ("firmware/settings.txt", "펌웨어 설정 ($$)",
            ControllerConnected ? ToBytes(FirmwareSettings) : null, ControllerConnected ? "수집 안됨" : "미연결");
        if (!string.IsNullOrWhiteSpace(FirmwareCollectError))
            yield return ("firmware/collect_error.txt", "펌웨어 수집 오류", ToBytes(FirmwareCollectError), "없음");
    }

    private string BuildManifestPreview() =>
        JsonSerializer.Serialize(new
        {
            createdAt = CreatedAt.ToString("O"),
            source = Source.ToString(),
            title = Title,
            appVersion = AppVersion,
            osVersion = OsVersion,
            controllerConnected = ControllerConnected,
            abnormalFirmwareReset = HasAbnormalFirmwareReset(),
            hasBlackboxBinary = FirmwareBlackboxBin is { Length: > 0 },
            userConsent = UserConsent,
            userNote = UserNote
        }, new JsonSerializerOptions { WriteIndented = true });

    private static void WriteZipBytesEntry(ZipArchive zip, string entryPath, byte[] content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        stream.Write(content, 0, content.Length);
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
