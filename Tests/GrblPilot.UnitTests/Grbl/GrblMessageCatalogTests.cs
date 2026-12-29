/*
 * GrblMessageCatalogTests.cs - part of GrblPilot unit tests
 */

using FluentAssertions;
using GrblPilot.Core.Grbl;
using Xunit;

namespace GrblPilot.UnitTests.Grbl;

public sealed class GrblMessageCatalogTests
{
    [Theory]
    [InlineData(1, "Alarm_1", "Hard limit triggered")]
    [InlineData(2, "Alarm_2", "Soft limit triggered")]
    [InlineData(10, "Alarm_10", "Emergency stop triggered")]
    public void KnownAlarmCode_MapsToKeyAndDescriptionWithoutCodeNumber(int code, string expectedKey, string expectedFallback)
    {
        GrblMessageCatalog.GetAlarmResourceKey(code).Should().Be(expectedKey);
        GrblMessageCatalog.GetAlarmFallback(code).Should().Be(expectedFallback);
        expectedFallback.Should().NotContainEquivalentOf("ALARM");
    }

    [Fact]
    public void UnknownAlarmCode_FallsBackToGenericDescription()
    {
        GrblMessageCatalog.GetAlarmResourceKey(999).Should().Be(GrblMessageCatalog.UnknownAlarmKey);
        GrblMessageCatalog.GetAlarmFallback(999).Should().Be(GrblMessageCatalog.UnknownAlarmFallback);
    }

    [Theory]
    [InlineData(9, "Error_9", "G-code locked during alarm or jog")]
    [InlineData(20, "Error_20", "Unsupported or invalid G-code command")]
    [InlineData(40, "Error_40", "Tool change in progress — finish tool change first")]
    public void KnownErrorCode_MapsToKeyAndDescriptionWithoutCodeNumber(int code, string expectedKey, string expectedFallback)
    {
        GrblMessageCatalog.GetErrorResourceKey(code).Should().Be(expectedKey);
        GrblMessageCatalog.GetErrorFallback(code).Should().Be(expectedFallback);
        expectedFallback.Should().NotContainEquivalentOf("error:");
    }

    [Fact]
    public void UnknownErrorCode_FallsBackToGenericDescription()
    {
        GrblMessageCatalog.GetErrorResourceKey(999).Should().Be(GrblMessageCatalog.UnknownErrorKey);
        GrblMessageCatalog.GetErrorFallback(999).Should().Be(GrblMessageCatalog.UnknownErrorFallback);
    }

    [Theory]
    [InlineData("ALARM:2", "Alarm_2", "Soft limit triggered")]
    [InlineData("error:9", "Error_9", "G-code locked during alarm or jog")]
    [InlineData("ALARM:999", GrblMessageCatalog.UnknownAlarmKey, GrblMessageCatalog.UnknownAlarmFallback)]
    [InlineData("error:999", GrblMessageCatalog.UnknownErrorKey, GrblMessageCatalog.UnknownErrorFallback)]
    public void TryDescribeProtocolLine_ResolvesAlarmAndErrorLines(string line, string expectedKey, string expectedFallback)
    {
        GrblMessageCatalog.TryDescribeProtocolLine(line, out string key, out string fallback).Should().BeTrue();
        key.Should().Be(expectedKey);
        fallback.Should().Be(expectedFallback);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ok")]
    [InlineData("Connection timed out")]
    public void TryDescribeProtocolLine_ReturnsFalseForOtherText(string? line)
    {
        GrblMessageCatalog.TryDescribeProtocolLine(line, out _, out _).Should().BeFalse();
    }
}
