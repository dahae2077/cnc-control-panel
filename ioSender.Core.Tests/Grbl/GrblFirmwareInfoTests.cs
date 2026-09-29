/*
 * GrblFirmwareInfoTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2026-06-19
 */

using ioSender.Core.GCode;
using ioSender.Core.Grbl;

namespace ioSender.Core.Tests.Grbl;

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
        info.ParseNewOptions("ENUMS,EXPR,ATC,SD");

        info.HasEnums.Should().BeTrue();
        info.ExpressionsSupported.Should().BeTrue();
        info.HasATC.Should().BeTrue();
        info.HasSDCard.Should().BeTrue();
    }

    [Fact]
    public void AxisIndexToLetter_0_ReturnsX()
    {
        var result = GrblFirmwareInfo.AxisIndexToLetter(0);

        result.Should().Be("X");
    }

    [Fact]
    public void AxisLetterToIndex_Y_Returns1()
    {
        var result = GrblFirmwareInfo.AxisLetterToIndex("Y");

        result.Should().Be(1);
    }

    [Fact]
    public void AxisLetterToFlag_Z_ReturnsAxisFlagZ()
    {
        var result = GrblFirmwareInfo.AxisLetterToFlag("Z");

        result.Should().Be(AxisFlags.Z);
    }
}
