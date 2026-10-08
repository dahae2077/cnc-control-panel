/*
 * GrblFirmwareInfoTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2026-06-19
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Tests.Grbl;

public class GrblFirmwareInfoTests
{
    [Fact]
    public void ParseIdentity_GrblV1_3_ReturnsCorrectVersion()
    {
        // $I+ extended responses use three-part colon format: [VER:version:identity]
        // ParseInfoExtended handles this correctly, splitting on all colons.
        var info = new GrblFirmwareInfo();
        info.ParseInfoExtended("[VER:1.3b.20201109:someid]");

        info.Version.Should().Be("1.3b.20201109");
        info.Build.Should().Be(20201109);
    }

    [Fact]
    public void ParseIdentity_WithOptions_ExtractsOptions()
    {
        // ParseInfoLine handles individual bracket segments.
        // Parse the VER line first to establish base info, then OPT.
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[VER:1.3b.20201109:someid]");
        info.ParseInfoLine("[OPT:V,15,128]");

        info.HasVariableSpindle.Should().BeTrue();
        info.PlanBufferSize.Should().Be(15);
        info.SerialBufferSize.Should().Be(128);
    }

    [Fact]
    public void ParseIdentity_WithAxes_ExtractsNumAxes()
    {
        // AXS extended format uses three-part colon separation.
        // ParseInfoExtended handles [AXS:3:XYZ].
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[VER:1.3b.20201109:someid]");
        info.ParseInfoExtended("[AXS:3:XYZ]");

        info.NumAxes.Should().Be(3);
        info.AxisLetters.Should().Be("XYZ");
    }

    [Fact]
    public void ParseNewOptions_Enums_ParsesCorrectly()
    {
        var info = new GrblFirmwareInfo();
        info.ParseNewOptions("ENUMS,EXPR,ATC");

        info.HasEnums.Should().BeTrue();
        info.ExpressionsSupported.Should().BeTrue();
        info.HasATC.Should().BeTrue();
    }

    [Fact]
    public void AxisIndexToLetter_0_ReturnsX()
    {
        var result = GrblAxisUtils.AxisIndexToLetter(0);

        result.Should().Be("X");
    }

    [Fact]
    public void AxisLetterToIndex_Y_Returns1()
    {
        var result = GrblAxisUtils.AxisLetterToIndex("Y");

        result.Should().Be(1);
    }

    [Fact]
    public void AxisLetterToFlag_Z_ReturnsAxisFlagZ()
    {
        var result = GrblAxisUtils.AxisLetterToFlag("Z");

        result.Should().Be(AxisFlags.Z);
    }

    [Fact]
    public void AxisIndexToLetter_WithCustomAxisLetters_UsesThem()
    {
        GrblAxisUtils.AxisIndexToLetter(1, "ABC").Should().Be("B");
    }

    [Fact]
    public void AxisLetterToIndex_WithCustomAxisLetters_UsesThem()
    {
        GrblAxisUtils.AxisLetterToIndex("B", "ABC").Should().Be(1);
    }

    [Fact]
    public void AxisIndexToFlag_X_ReturnsAxisFlagX()
    {
        GrblAxisUtils.AxisIndexToFlag(0).Should().Be(AxisFlags.X);
    }

    [Fact]
    public void AxisLetterToFlag_WithCustomAxisLetters_UsesThem()
    {
        GrblAxisUtils.AxisLetterToFlag("C", "ABC").Should().Be(AxisFlags.Z);
    }

    // ── OPT field ───────────────────────────────────────

    [Fact]
    public void ParseOptions_ReadsFeatureFlagsAndBuffers()
    {
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[OPT:VZ,15,128]");

        info.HasVariableSpindle.Should().BeTrue();
        info.ForceSetOrigin.Should().BeTrue();
        info.PlanBufferSize.Should().Be(15);
        info.SerialBufferSize.Should().Be(128);
    }

    [Fact]
    public void ParseOptions_DefaultSpindleIsReversible()
    {
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[OPT:V,15,128]");

        info.HasReversableSpindle.Should().BeTrue();
    }

    [Fact]
    public void ParseOptions_D_FlagMarksSpindleAsNotReversible()
    {
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[OPT:VD,15,128]");

        info.HasReversableSpindle.Should().BeFalse();
    }

    [Fact]
    public void ParseOptions_PlusFlagEnablesSafetyDoor()
    {
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[OPT:+,15,128]");

        info.OptionalSignals.Should().HaveFlag(Signals.SafetyDoor);
    }

    [Fact]
    public void ParseOptions_AxisAndToolCounts_AreReadForGrblHAL()
    {
        // The axes element is only honoured when the firmware was identified as
        // grblHAL, so the identity must be parsed first.
        var info = new GrblFirmwareInfo();
        info.ParseIdentity("[$I+:1.1f.20230401:grblHAL 20230401]");
        info.IsGrblHAL.Should().BeTrue();

        info.ParseInfoLine("[OPT:V,35,254,4,2]");

        info.NumAxes.Should().Be(4);
        info.NumTools.Should().Be(2);
    }

    [Fact]
    public void ParseNewOptions_MalformedProbes_DoNotThrow()
    {
        var info = new GrblFirmwareInfo();

        Action empty = () => info.ParseNewOptions("PROBES=");
        Action text = () => info.ParseNewOptions("PROBES=abc");

        empty.Should().NotThrow();
        text.Should().NotThrow();
    }

    [Fact]
    public void ParseOptions_MalformedNumbers_DoNotThrow()
    {
        // Controller responses are untrusted input; a firmware that reports
        // non-numeric buffer sizes must not crash the application.
        var info = new GrblFirmwareInfo();

        Action act = () => info.ParseInfoLine("[OPT:V,abc,def]");

        act.Should().NotThrow();
    }

    [Fact]
    public void NumAxes_BuildsPositionFormatStringFromAxisLetters()
    {
        // PositionFormatString is produced by the NumAxes setter and must use the
        // firmware's reported axis letters (not the default set).
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[VER:1.3b.20201109:someid]");
        info.ParseInfoExtended("[AXS:3:XYZ]");

        info.NumAxes.Should().Be(3);
        info.AxisLetters.Should().Be("XYZ");
        info.PositionFormatString.Should().Be("X: {0}  Y: {1}  Z: {2}");
    }

    [Fact]
    public void NumAxes_WithNonDefaultAxisLetters_UsesReportedLetters()
    {
        var info = new GrblFirmwareInfo();
        info.ParseInfoLine("[VER:1.3b.20201109:someid]");
        info.ParseInfoExtended("[AXS:2:AB]");

        info.NumAxes.Should().Be(2);
        info.PositionFormatString.Should().Be("A: {0}  B: {1}");
    }
}
