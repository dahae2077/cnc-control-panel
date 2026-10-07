using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Wpf.App.Rendering;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UITests.Rendering;

/// <summary>
/// The viewer follows the application's theme: the background it is drawn on, and the writings that
/// have to be read on that background. Rendered for real, because "is this text legible" is a question
/// about pixels — the colour it was told to use is not evidence.
/// </summary>
/// <remarks>
/// The theme service itself (<c>WpfThemeService</c>, and the viewer following it through the real
/// container) is pinned by the <c>viewer-theme</c> and <c>theme-switch</c> scenarios: its <c>Apply</c>
/// touches the WPF <c>Application</c>, and calling it from here hits a thread check.
/// <para>
/// Serialised with the scenarios: rendering bitmaps on a second thread while a scenario waits on an
/// animation is how a timing-sensitive scenario turns into a flake.
/// </para>
/// </remarks>
[Collection(UiCollection.Name)]
public class ViewerThemeTests
{
    private static readonly ViewportSize Viewport = new(400d, 300d);

    /// <summary>What the canvas paints behind the readout, per theme.</summary>
    private const int DarkPaper = 0x1E;
    private const int LightPaper = 0xF5;    // WhiteSmoke

    [Fact]
    public void TheReadoutIsDarkOnALightViewerAndLightOnADarkOne()
    {
        // The readout is drawn over the viewer's own background in the lower left corner, where nothing
        // else is drawn. On a light viewer it was nearly white — invisible.
        CountInk(Readout(lightPaper: true), LightPaper, darker: true).Should().BeGreaterThan(50,
            "the readout on a light viewer is written in a colour that reads on it");
        CountInk(Readout(lightPaper: false), DarkPaper, darker: false).Should().BeGreaterThan(50,
            "the readout on a dark viewer is written in a colour that reads on it");
    }

    /// <summary>The readout's own corner, drawn on the background the theme asks for.</summary>
    private static byte[] Readout(bool lightPaper)
    {
        bool isDark = !lightPaper;

        var config = new GCodeViewerConfig { BlackBackground = isDark, ShowTextOverlay = true };
        var camera = new ViewerCamera();
        var decor = new ViewportDecorRenderer();
        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(isDark
                    ? new SolidColorBrush(Color.FromRgb(DarkPaper, DarkPaper, DarkPaper))
                    : Brushes.WhiteSmoke,
                null, new Rect(0, 0, Viewport.Width, Viewport.Height));

            decor.Render(context, Bounds(), camera, Viewport, config, new Point3D(0d, 0d, 0d),
                "X 0.000  Y 0.000  Z 0.000", 1d, null);
        }

        var bitmap = new RenderTargetBitmap((int)Viewport.Width, (int)Viewport.Height, 96, 96,
            PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = (int)Viewport.Width * 4;
        var pixels = new byte[stride * (int)Viewport.Height];
        bitmap.CopyPixels(pixels, stride, 0);

        return pixels;
    }

    /// <summary>
    /// Pixels of the readout's corner that are clearly darker (or lighter) than the paper they are on.
    /// </summary>
    /// <remarks>
    /// The measure is against the paper rather than against black or white, because the readout is
    /// written over the viewer's own background: on a light viewer a "dark" readout is composited to a
    /// grey — antialiased text is a blend — and the colour it replaced was itself almost white, so
    /// counting "clearly darker than the paper" is what tells the two apart. The corner belongs to the
    /// readout alone: the grid, the axes, the part's box and the tool all sit around the origin in the
    /// middle of the pane, and the two orientation widgets are in the other corners.
    /// </remarks>
    private static int CountInk(byte[] pixels, int paper, bool darker)
    {
        const int Clear = 60;   // how far from the paper a pixel has to be to count as ink

        int width = (int)Viewport.Width;
        int height = (int)Viewport.Height;
        int limit = darker ? paper - Clear : paper + Clear;
        int ink = 0;

        for (int y = height - 40; y < height - 6; y++)
        {
            for (int x = 6; x < width / 2; x++)
            {
                int i = (y * width + x) * 4;
                int blue = pixels[i];
                int green = pixels[i + 1];
                int red = pixels[i + 2];

                bool matches = darker
                    ? red < limit && green < limit && blue < limit
                    : red > limit && green > limit && blue > limit;

                if (matches)
                    ink++;
            }
        }

        return ink;
    }

    private static GcodeBoundingBox Bounds()
    {
        var bounds = new GcodeBoundingBox();
        bounds.AddPoint(new Point3D(-10d, -10d, -10d));
        bounds.AddPoint(new Point3D(10d, 10d, 0d));
        bounds.Conclude();
        return bounds;
    }
}
