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
    public void BuildTextReport_IncludesFirmwareAndAppExceptionSections()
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
            FirmwareSettings = "$0=10",
            UnhandledExceptionText = "System.InvalidOperationException: boom",
            AppLogEntries = new[] { "[10:00:00.000] [WARN] test" },
            UserNote = "가공 대기 중 발생",
            UserConsent = true
        };

        string text = bundle.BuildTextReport();
        text.Should().Contain("[USER NOTE]");
        text.Should().Contain("[APP UNHANDLED EXCEPTION]");
        text.Should().Contain("--- $I ---");
        text.Should().Contain("--- $DIAG ---");
        text.Should().Contain("--- $$ ---");
        text.Should().Contain("[APP LOG] (1 entries)");
        text.Should().Contain("Consent   : True");
    }
}
