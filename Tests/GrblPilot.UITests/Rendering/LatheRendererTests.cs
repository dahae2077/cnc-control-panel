/*
 * LatheRendererTests.cs - part of GrblPilot UI tests
 *
 * The lathe picture is framed from the part's own bounds. A part with no length or no diameter cannot
 * be drawn at all, and framing has to say so — dividing by it gives an endless scale and a picture of
 * nothing. Both of those come from the parameters, so both are checked here rather than on screen.
 *
 * v0.01 / 2026-10-18 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.App.Features.Lathe;
using GrblPilot.Core.Lathe;

namespace GrblPilot.UITests.Rendering;

/// <summary>The frame a lathe picture is drawn in: it exists only when the part has a length and a width.</summary>
public class LatheRendererTests
{
    private static readonly Rect Area = new(0d, 0d, 400d, 300d);

    /// <summary>
    /// 길이(zBack = zRight)가 없는 부품은 그릴 것이 없다. 이때 프레임을 만들어 버리면 가로 배율이
    /// 무한대가 되고, 그림은 아무것도 아닌 것을 그린다.
    /// </summary>
    [Fact]
    public void TryFrame_RefusesAPartWithNoLength()
    {
        LathePreview preview = Preview(stockDiameter: 40d, zBack: 0d, zRight: 0d);

        LatheRenderer.Frame.TryFrame(preview, Area, dimensions: false, stretch: true, out _)
            .Should().BeFalse("길이가 없는 부품은 그릴 수 없다");
    }

    /// <summary>지름이 없는 부품도 마찬가지다 — 세로 배율이 무한대가 된다.</summary>
    [Fact]
    public void TryFrame_RefusesAPartWithNoDiameter()
    {
        LathePreview preview = Preview(stockDiameter: 0d, zBack: -40d, zRight: 0d);

        LatheRenderer.Frame.TryFrame(preview, Area, dimensions: false, stretch: true, out _)
            .Should().BeFalse("지름이 없는 부품은 그릴 수 없다");
    }

    /// <summary>둘 다 있으면 프레임이 서고, 그 안에 그릴 자리가 남는다.</summary>
    [Fact]
    public void TryFrame_FramesAPartThatHasBoth()
    {
        LathePreview preview = Preview(stockDiameter: 40d, zBack: -40d, zRight: 0d);

        LatheRenderer.Frame.TryFrame(preview, Area, dimensions: false, stretch: true,
                                     out LatheRenderer.Frame frame)
            .Should().BeTrue("길이도 지름도 있다");

        frame.Plot.Width.Should().BeGreaterThan(0d, "그릴 자리가 남아야 한다");
        frame.Plot.Height.Should().BeGreaterThan(0d);
    }

    private static LathePreview Preview(double stockDiameter, double zBack, double zRight) => new()
    {
        StockDiameter = stockDiameter,
        ZBack = zBack,
        ZRight = zRight,
        Finished = [],
        Stages = []
    };
}
