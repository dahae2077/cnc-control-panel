using System.IO.Compression;
using FluentAssertions;
using GrblPilot.Core.Diagnostics;
using Xunit;

namespace GrblPilot.UnitTests;

public class DiagnosticReportBundleTests
{
    [Fact]
    public void HasAbnormalFirmwareReset_DetectsIwdgAndFault()
    {
        DiagnosticReportBundle.HasAbnormalFirmwareReset(
            "[DIAG:VER=1|UP=100|BOOT=2|RST=IWDG|IWDG=1|FAULT=0|PREV_UP=5000]")
            .Should().BeTrue();

        DiagnosticReportBundle.HasAbnormalFirmwareReset(
            "[DIAG:VER=1|UP=100|BOOT=2|RST=SW|IWDG=0|FAULT=1|PREV_UP=5000]")
            .Should().BeTrue();

        DiagnosticReportBundle.HasAbnormalFirmwareReset(
            "[DIAG:VER=1|UP=100|BOOT=1|RST=POR|IWDG=0|FAULT=0|PREV_UP=0]")
            .Should().BeFalse();

        DiagnosticReportBundle.HasAbnormalFirmwareReset(null).Should().BeFalse();
    }

    [Fact]
    public void WriteZipArchive_CreatesIndividualFilesAndManifest()
    {
        var bundle = new DiagnosticReportBundle
        {
            Source = DiagnosticReportSource.Combined,
            Title = "테스트 리포트",
            Summary = "요약",
            AppVersion = "0.1.0",
            OsVersion = "Windows",
            ControllerConnected = true,
            FirmwareBuildInfo = "[VER:1.1f]",
            FirmwareDiag = "[DIAG:VER=1|UP=123|BOOT=1|RST=POR|IWDG=0|FAULT=0|PREV_UP=0]",
            FirmwareBlackboxBin = new byte[] { 0x07, 0x4B, 0xAC, 0xB1, 0x01, 0x00 },
            FirmwareSnapshot = "--- ? ---\n<Idle|MPos:0,0,0>\n--- $G ---\n[GC:G0 G54]",
            FirmwareSettings = "$0=10",
            UnhandledExceptionText = "System.InvalidOperationException: boom",
            AppLogEntries = new[] { "[10:00:00.000] [WARN] test" },
            CommTraceEntries = new[] { "[10:00:00.001] TX > G0 X10", "[10:00:00.002] RX ok" },
            ActiveJobInfo = "File=test.nc\nLine=5 / 100\nState=Idle",
            UserNote = "가공 대기 중 발생",
            UserConsent = true
        };

        string zipPath = Path.Combine(Path.GetTempPath(), $"diag_test_{Guid.NewGuid():N}.zip");
        try
        {
            bundle.WriteZipArchive(zipPath);
            File.Exists(zipPath).Should().BeTrue();

            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            zip.Entries.Select(e => e.FullName).Should().Contain(new[]
            {
                "manifest.json",
                "app/exception.txt",
                "app/app_log.txt",
                "app/comm_trace.txt",
                "app/active_job.txt",
                "firmware/blackbox.bin",
                "firmware/info.txt",
                "firmware/diag.txt",
                "firmware/snapshot.txt",
                "firmware/settings.txt"
            });

            bundle.GetEntryBytes("firmware/blackbox.bin").Should().Equal(0x07, 0x4B, 0xAC, 0xB1, 0x01, 0x00);
            bundle.GetEntryContent("firmware/snapshot.txt").Should().Contain("[GC:G0 G54]");
            bundle.GetPackageEntries().Should().Contain(e => e.RelativePath == "firmware/blackbox.bin" && e.Status == "포함됨" && e.ByteCount == 6);
        }
        finally
        {
            if (File.Exists(zipPath))
                File.Delete(zipPath);
        }
    }
}
