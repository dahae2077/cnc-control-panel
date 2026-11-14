/*
 * MillingJobTests.cs - part of ioSender test library
 *
 * One setup: the operation list the console builds up, and the cutter that travels with each operation.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The job model: append, replace and remove keep the operator's order, and a spec cannot carry a
/// diameter the generator will not see.
/// </summary>
public class MillingJobTests
{
    [Fact]
    public void Add_AppendsInTheOperatorsOrder()
    {
        MillingJob job = Empty().Add(Face()).Add(Pocket());

        job.Operations.Should().HaveCount(2);
        job.Operations[0].Operation.Should().Be(MillingOperation.Face);
        job.Operations[1].Operation.Should().Be(MillingOperation.RectangularPocket);
    }

    [Fact]
    public void Replace_KeepsTheOrder()
    {
        MillingJob job = Empty().Add(Face()).Add(Pocket()).Replace(0, Pocket(depth: 5));

        job.Operations.Should().HaveCount(2);
        job.Operations[0].Operation.Should().Be(MillingOperation.RectangularPocket);
        job.Operations[1].Operation.Should().Be(MillingOperation.RectangularPocket);
        job.MaxDepth.Should().Be(5);
    }

    [Fact]
    public void RemoveAt_TakesOneOut()
    {
        MillingJob job = Empty().Add(Face()).Add(Pocket()).RemoveAt(0);

        job.Operations.Should().ContainSingle();
        job.Operations[0].Operation.Should().Be(MillingOperation.RectangularPocket);
    }

    [Fact]
    public void Move_TakesThePlaceItIsGiven()
    {
        MillingJob job = Empty().Add(Face(depth: 2)).Add(Pocket(depth: 3)).Move(1, 0);

        job.Operations[0].Operation.Should().Be(MillingOperation.RectangularPocket);
        job.Operations[1].Operation.Should().Be(MillingOperation.Face);
    }

    [Fact]
    public void Move_ToItsOwnPlace_ChangesNothing()
    {
        MillingJob job = Empty().Add(Face()).Add(Pocket());

        MillingJob moved = job.Move(1, 1);

        moved.Operations.Should().ContainInOrder(job.Operations);
    }

    [Fact]
    public void Move_UnknownIndex_Throws()
    {
        Action move = () => Empty().Add(Face()).Move(0, 3);

        move.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RemoveAt_UnknownIndex_Throws()
    {
        Action remove = () => Empty().RemoveAt(0);

        remove.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Replace_UnknownIndex_Throws()
    {
        Action replace = () => Empty().Replace(0, Face());

        replace.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void MaxDepth_IsTheDeepestOperation()
    {
        MillingJob job = Empty().Add(Face(depth: 2)).Add(Pocket(depth: 3));

        job.MaxDepth.Should().Be(3);
    }

    [Fact]
    public void MaxDepth_OfAnEmptyJob_IsZero() => Empty().MaxDepth.Should().Be(0);

    [Fact]
    public void Spec_IsConsistent_WhenTheDiameterMatches()
    {
        Face().IsConsistent.Should().BeTrue();
    }

    [Fact]
    public void Spec_IsInconsistent_WhenTheDiameterDiffers()
    {
        MillingOperationSpec spec = Face() with
        {
            Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 4 },
        };

        spec.IsConsistent.Should().BeFalse("the generator would cut with 6 mm while the job says 4 mm");
    }

    [Fact]
    public void Stock_IsInvalid_WhenAnySizeIsZero()
    {
        new MillingStock { Width = 0, Height = 50, Thickness = 20 }.IsValid.Should().BeFalse();
        new MillingStock { Width = 100, Height = 50, Thickness = 20 }.IsValid.Should().BeTrue();
    }

    private static MillingJob Empty() => new()
    {
        Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
    };

    private static MillingOperationSpec Face(double depth = 2) => new()
    {
        Operation = MillingOperation.Face,
        Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 6 },
        Parameters = new MillingParameters
        {
            Width = 100,
            Height = 50,
            Depth = depth,
            ToolDiameter = 6,
        },
    };

    private static MillingOperationSpec Pocket(double depth = 3) => new()
    {
        Operation = MillingOperation.RectangularPocket,
        Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 4 },
        Parameters = new MillingParameters
        {
            Width = 30,
            Height = 20,
            Depth = depth,
            ToolDiameter = 4,
        },
    };
}
