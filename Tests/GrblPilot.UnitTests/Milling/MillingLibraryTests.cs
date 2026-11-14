/*
 * MillingLibraryTests.cs - part of ioSender test library
 *
 * The speed table a recommendation is read from: the shipped rows, and a table the caller brings.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The table the advisor reads: every material the screen offers has a row, and a library built from
/// another table answers from that table alone.
/// </summary>
public class MillingLibraryTests
{
    [Fact]
    public void Shipped_TableHasARowForEveryMaterialTheScreenOffers()
    {
        var library = new MillingLibrary();

        foreach (MillingMaterial material in Enum.GetValues<MillingMaterial>())
            library.For(material).Material.Should().Be(material);
    }

    [Fact]
    public void For_AnswersFromTheTableItWasGiven()
    {
        MillingFeedPreset wood = MillingLibrary.Shipped.First(p => p.Material == MillingMaterial.Wood)
            with { FeedRate = 432 };

        var library = new MillingLibrary([wood]);

        library.For(MillingMaterial.Wood).FeedRate.Should().Be(432);
        library.Presets.Should().ContainSingle("the library holds what it was handed, not the shipped table");
    }

    [Fact]
    public void For_AMaterialTheTableDoesNotHold_Throws()
    {
        var library = new MillingLibrary(
            [MillingLibrary.Shipped.First(p => p.Material == MillingMaterial.Wood)]);

        Action forBrass = () => library.For(MillingMaterial.Brass);

        forBrass.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AnEmptyTable_IsRefused()
    {
        Action empty = () => _ = new MillingLibrary([]);

        empty.Should().Throw<ArgumentException>();
    }
}
