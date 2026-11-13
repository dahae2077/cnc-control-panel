/*
 * LatheCommandParserTests.cs - part of ioSender test library
 *
 * The operator's Korean line read into one step.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.UnitTests.Lathe;

/// <summary>
/// A line is read the way a turner says it: the word first, then the sizes, in either spelling — a
/// sentence with particles ("20에서 16까지") or named sizes ("시작 = 20 끝 = 16"). A size that cannot be
/// defaulted is reported, never guessed at.
/// </summary>
public class LatheCommandParserTests
{
    private readonly LatheCommandParser _parser = new();

    private static readonly LatheParameters Settings = new()
    {
        StockDiameter = 40, StockLength = 60, StartDiameter = 10, Length = 20, Depth = 1,
        Pitch = 1.5, ThreadPasses = 4, ToolWidth = 3, FeedRate = 200,
    };

    /// <summary>The word a console lists, so a screen can show what it understands.</summary>
    [Fact]
    public void TheKeywords_AreTheWordsTheConsoleLists()
    {
        _parser.Keywords.Should().Contain(["단면", "외경", "나사"]);
    }

    /// <summary>A facing cut reads its depth, with or without a unit, and takes the setting's without one.</summary>
    [Theory]
    [InlineData("단면 1.5", 1.5)]
    [InlineData("단면 1.5mm", 1.5)]
    [InlineData("면 2", 2)]
    [InlineData("단면", 1)]
    public void Facing_ReadsTheDepth(string line, double depth)
    {
        LatheStep step = Valid(line);

        step.Type.Should().Be(LatheStepType.Facing);
        step.Depth.Should().Be(depth);
    }

    /// <summary>
    /// Turning reads a range as a taper ("20에서 16까지"), three loose numbers in the script's own
    /// order (start, end, length), and two loose numbers as a size and the length to take it over —
    /// the console says the step back, so a misreading is seen before it is cut.
    /// </summary>
    [Fact]
    public void Turning_ReadsItsTwoSizesAndTheLength()
    {
        AssertTurning(Valid("외경 20에서 16까지 30"), 20, 16, 30);
        AssertTurning(Valid("외경 시작 20 끝 16 길이 30"), 20, 16, 30);
        AssertTurning(Valid("외경 20 16 30"), 20, 16, 30);
        AssertTurning(Valid("외경 20 16"), Settings.StockDiameter, 20, 16);
        AssertTurning(Valid("외경 16"), Settings.StockDiameter, 16, Settings.Length);
        AssertTurning(Valid("외경 16 30mm 깎아줘"), Settings.StockDiameter, 16, 30);
    }

    /// <summary>A step is turned to its one size, over a length that falls back to the setting's.</summary>
    [Fact]
    public void Profiling_ReadsTheStepAndItsLength()
    {
        LatheStep step = Valid("단차 16 길이 30");

        step.Type.Should().Be(LatheStepType.Profiling);
        step.TargetDiameter.Should().Be(16);
        step.Length.Should().Be(30);

        Valid("단차 16").Length.Should().Be(Settings.Length);
    }

    /// <summary>
    /// A groove is read in either order of its numbers, and 절단 is the same cut taken to the centre.
    /// </summary>
    [Fact]
    public void Grooving_ReadsItsDepthPositionAndWidth()
    {
        LatheStep named = Valid("홈 16 길이 15 폭 3");
        named.Type.Should().Be(LatheStepType.Grooving);
        named.TargetDiameter.Should().Be(16);
        named.Length.Should().Be(15);
        named.GrooveWidth.Should().Be(3);

        LatheStep listed = Valid("홈 15 16 3");
        listed.Length.Should().Be(15);
        listed.TargetDiameter.Should().Be(16);
        listed.GrooveWidth.Should().Be(3);

        LatheStep parting = Valid("절단 15");
        parting.Type.Should().Be(LatheStepType.Grooving);
        parting.TargetDiameter.Should().Be(0);
        parting.Length.Should().Be(15);
        parting.GrooveWidth.Should().Be(Settings.ToolWidth);
    }

    /// <summary>A bore reads the hole it starts from, the hole wanted and the depth.</summary>
    [Fact]
    public void Boring_ReadsTheHoleAndTheDepth()
    {
        LatheStep step = Valid("내경 10 14 25");

        step.Type.Should().Be(LatheStepType.Boring);
        step.StartDiameter.Should().Be(10);
        step.TargetDiameter.Should().Be(14);
        step.Length.Should().Be(25);

        // The hole that is there falls back to the setting's; a bore that would not open it is refused.
        Valid("내경 지름 14 길이 25").StartDiameter.Should().Be(Settings.StartDiameter);
        _parser.Parse("내경 12", Settings).IsValid.Should().BeFalse(
            "a bore below the hole that is already there would cut air");
    }

    /// <summary>A thread is read the way it is bought, and its pitch falls back to the setting's.</summary>
    [Fact]
    public void Threading_ReadsTheThreadPitchLengthAndPasses()
    {
        LatheStep bought = Valid("나사 M16x1.5 길이 15 패스 4");
        bought.Type.Should().Be(LatheStepType.Threading);
        bought.TargetDiameter.Should().Be(16);
        bought.Pitch.Should().Be(1.5);
        bought.Length.Should().Be(15);
        bought.ThreadPasses.Should().Be(4);

        Valid("나사 M16×1.5 길이 15").Pitch.Should().Be(1.5);
        Valid("나사 M16 길이 15").Pitch.Should().Be(Settings.Pitch);
        Valid("나사 16 1.5 15 4").ThreadPasses.Should().Be(4);
    }

    /// <summary>A move reads the axes it names, and a bare number is not guessed at.</summary>
    [Fact]
    public void AMove_ReadsTheAxesItNames()
    {
        LatheStep rapid = Valid("급속 X20 Z5");
        rapid.Type.Should().Be(LatheStepType.Rapid);
        rapid.X.Should().Be(20);
        rapid.Z.Should().Be(5);

        Valid("급속 X 20 Z -5").Z.Should().Be(-5);
        Valid("이송 Z2").Type.Should().Be(LatheStepType.Feed);
        _parser.Parse("급속 20", Settings).Error.Should().Be(LatheCommandError.MissingValue,
            "an axis is not guessed from one number");
    }

    /// <summary>The spindle reads its speed and its direction, and stopping it is the same as 정지.</summary>
    [Fact]
    public void TheSpindle_ReadsItsSpeedAndDirection()
    {
        LatheStep clockwise = Valid("스핀들 900");
        clockwise.Type.Should().Be(LatheStepType.SpindleOn);
        clockwise.SpindleRpm.Should().Be(900);
        clockwise.Clockwise.Should().BeTrue();

        LatheStep reverse = Valid("스핀들 역 500");
        reverse.SpindleRpm.Should().Be(500);
        reverse.Clockwise.Should().BeFalse();

        Valid("정지").Type.Should().Be(LatheStepType.SpindleOff);
        Valid("스핀들정지").Type.Should().Be(LatheStepType.SpindleOff);
    }

    /// <summary>A wait reads its seconds, and a note keeps the operator's words exactly.</summary>
    [Fact]
    public void AWaitAndANote_AreRead()
    {
        Valid("대기 2초").DwellSeconds.Should().Be(2);
        Valid("대기").DwellSeconds.Should().Be(1);
        Valid("메모 황삭 끝 — 다음은 정삭").Text.Should().Be("황삭 끝 — 다음은 정삭");
    }

    /// <summary>What the console cannot read is said so, by name.</summary>
    [Fact]
    public void WhatCannotBeRead_IsReported()
    {
        _parser.Parse(string.Empty, Settings).Error.Should().Be(LatheCommandError.Empty);
        _parser.Parse("   ", Settings).Error.Should().Be(LatheCommandError.Empty);
        _parser.Parse("드릴 5", Settings).Error.Should().Be(LatheCommandError.UnknownWord);
        _parser.Parse("외경 20 길이", Settings).Error.Should().Be(LatheCommandError.MissingValue);
        _parser.Parse("나사", Settings).Error.Should().Be(LatheCommandError.MissingValue);
    }

    /// <summary>A line that cuts nothing is refused rather than turned into a program.</summary>
    [Fact]
    public void ASizeThatWouldCutNothing_IsReported()
    {
        _parser.Parse("단면 0", Settings).IsValid.Should().BeFalse();
        _parser.Parse("외경 0 16 30", Settings).IsValid.Should().BeFalse();
        _parser.Parse("대기 0", Settings).IsValid.Should().BeFalse();
    }

    /// <summary>
    /// A particle can ride on the word rather than stand between it and its sizes: a turner says
    /// "외경은 16 30" as readily as "외경 16 30", and both are the same turn.
    /// </summary>
    [Theory]
    [InlineData("외경은 16 30")]
    [InlineData("외경을 16 30")]
    [InlineData("단면은 1")]
    [InlineData("홈은 16 10 3")]
    public void AWordWithItsParticleOn_IsStillTheWord(string line)
    {
        _parser.Parse(line, Settings).Error.Should().Be(LatheCommandError.None, $"'{line}' must read");
    }

    private LatheStep Valid(string line)
    {
        LatheCommandResult result = _parser.Parse(line, Settings);

        result.Error.Should().Be(LatheCommandError.None, $"'{line}' must read");
        return result.Step!;
    }

    private static void AssertTurning(LatheStep step, double start, double end, double length)
    {
        step.Type.Should().Be(LatheStepType.Turning);
        step.StartDiameter.Should().Be(start);
        step.EndDiameter.Should().Be(end);
        step.Length.Should().Be(length);
    }
}
