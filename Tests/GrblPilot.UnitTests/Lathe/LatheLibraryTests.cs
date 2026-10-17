/*
 * LatheLibraryTests.cs - part of ioSender test library
 *
 * The thread and material tables: the numbers the console fills in for the operator.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.UnitTests.Lathe;

/// <summary>
/// A thread is found however it is said — by name, by size, by size and pitch — and a material by its
/// Korean name or the shop's abbreviation. A word the table does not know is answered with nothing,
/// so the console keeps the operator's own number.
/// </summary>
public class LatheLibraryTests
{
    private readonly LatheLibrary _library = new();

    /// <summary>A bare size means the coarse thread of that size.</summary>
    [Theory]
    [InlineData("M16", 16, 2)]
    [InlineData("m16", 16, 2)]
    [InlineData("16", 16, 2)]
    [InlineData("M16×1.5", 16, 1.5)]
    [InlineData("M16x1.5", 16, 1.5)]
    [InlineData("16X1.5", 16, 1.5)]
    [InlineData("M24*2", 24, 2)]
    public void AThread_IsFoundHoweverItIsSaid(string text, double diameter, double pitch)
    {
        LatheThread? thread = _library.FindThread(text);

        thread.Should().NotBeNull();
        thread!.Diameter.Should().Be(diameter);
        thread.Pitch.Should().Be(pitch);
    }

    /// <summary>A fine pitch the table does not carry falls back to the coarse thread of that size.</summary>
    [Fact]
    public void AnUnknownFinePitch_FallsBackToTheCoarseThread()
    {
        LatheThread? thread = _library.FindThread("M16x1.75");

        thread.Should().NotBeNull();
        thread!.Pitch.Should().Be(2);
        thread.IsCoarse.Should().BeTrue();
    }

    /// <summary>A size the table does not carry is not guessed at.</summary>
    [Theory]
    [InlineData("M40")]
    [InlineData("나사")]
    [InlineData("")]
    [InlineData("   ")]
    public void AnUnknownThread_IsNotGuessed(string text)
    {
        _library.FindThread(text).Should().BeNull();
    }

    /// <summary>A material is found by its name or by the abbreviation written on the job card.</summary>
    [Theory]
    [InlineData("알루미늄", "알루미늄")]
    [InlineData("알루", "알루미늄")]
    [InlineData("AL", "알루미늄")]
    [InlineData("SS400", "연강")]
    [InlineData("sus304", "스테인리스")]
    [InlineData("황동", "황동")]
    [InlineData("아크릴", "플라스틱")]
    public void AMaterial_IsFoundByNameOrAlias(string text, string name)
    {
        LatheMaterialPreset? material = _library.FindMaterial(text);

        material.Should().NotBeNull();
        material!.Name.Should().Be(name);
    }

    /// <summary>An unknown material leaves the console's own speeds alone.</summary>
    [Fact]
    public void AnUnknownMaterial_IsNotGuessed()
    {
        _library.FindMaterial("티타늄").Should().BeNull();
    }

    /// <summary>
    /// A material fills in the speeds and asks for constant surface speed; everything the operator set
    /// that is not a speed — the bar, the clearance, the tool — is left as it was.
    /// </summary>
    [Fact]
    public void AMaterial_AppliesItsSpeedsAndKeepsTheRest()
    {
        LatheParameters settings = new()
        {
            StockDiameter = 42, StockLength = 75, Clearance = 3, ToolWidth = 4, MaxRpm = 1800,
        };

        LatheParameters aluminium = _library.FindMaterial("AL")!.ApplyTo(settings);

        aluminium.SpindleMode.Should().Be(SpindleSpeedMode.ConstantSurface);
        aluminium.SurfaceSpeed.Should().Be(250);
        aluminium.FeedRate.Should().Be(200);
        aluminium.PlungeFeedRate.Should().Be(80);
        aluminium.StepDown.Should().Be(1.5);

        aluminium.StockDiameter.Should().Be(42);
        aluminium.StockLength.Should().Be(75);
        aluminium.Clearance.Should().Be(3);
        aluminium.ToolWidth.Should().Be(4);
        aluminium.MaxRpm.Should().Be(1800);
    }
}
