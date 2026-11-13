/*
 * CaptureElementTests.cs - part of GrblPilot UI tests
 *
 * Contract: `Ui.CaptureElement` saves the control's **own** pixels — also when the control sits away
 * from its parent's origin, which is what the THC panel in the shell does (`iss-0031`).
 *
 * Why this scenario exists: the capture used to render the visual directly, and a render applies the
 * element's parent-relative offset. A control 157 wide at (120,90) therefore came out **fully
 * transparent** — a 290-byte single-colour PNG that a person judging it reads as "the panel is
 * blank", which is worse than having no picture at all. Every scenario that captured a panel was
 * arranged at the top left to dodge it; nothing was watching the *picture* itself, so it stayed.
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrblPilot.App.Features.MachineStatus;
using GrblPilot.UI.Features.MachineStatus;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

[Collection(UiCollection.Name)]
public sealed class CaptureElementTests : UiTestBase
{
    public CaptureElementTests(ITestOutputHelper output) : base(output)
    {
    }

    [Fact]
    public void 패널이_창_안쪽_빈자리에_있어도_제_픽셀이_찍힌다() =>
        RunScenario("capture-element-offset", (session, artifacts) =>
        {
            StatusViewModel vm = session.Services.GetRequiredService<StatusViewModel>();
            vm.IsFlood = false;
            vm.IsMist = false;

            var panel = new CoolantPanelView
            {
                Width = 157d,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                // Not the parent's (0,0) — this offset is exactly what used to push the picture away.
                Margin = new Thickness(120, 90, 0, 0),
            };

            UiViewHost.OnInactiveWindow(session, panel, vm, ui =>
            {
                string path = Path.Combine(artifacts.Root, "capture-offset.png");
                ui.CaptureElement("coolant.view", path);

                Picture picture = Picture.Read(path);

                picture.Width.Should().Be((int)Math.Ceiling(panel.ActualWidth),
                    "the picture is the control, so it has the control's size");
                picture.Height.Should().Be((int)Math.Ceiling(panel.ActualHeight));
                picture.Opaque.Should().BeGreaterThan(picture.Total * 19 / 20,
                    "the control must be in the picture — all-transparent is what the offset used to do (iss-0031)");
                picture.BeyondBackground.Should().BeGreaterThan(100,
                    "the rows and their state must be in it too — a background alone is not a picture");
            });
        });

    /// <summary>
    /// The controls inside the control come with it. The lathe talk panel is the case that found this:
    /// a render aimed at the panel alone drew its echo box and its help line but left the input row —
    /// the field and the two keys an operator actually presses — as an empty band.
    /// </summary>
    [Fact]
    public void 컨트롤_안의_입력_컨트롤도_그_패널_사진에_들어온다() =>
        RunScenario("capture-element-controls", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            session.Ui.Pump();

            string path = Path.Combine(artifacts.Root, "conversation.png");
            session.Ui.CaptureElement("lathe.conversation", path);

            var panel = session.Ui.Require<FrameworkElement>("lathe.conversation");
            var say = session.Ui.Require<FrameworkElement>("lathe.button.say");
            Point at = say.TransformToAncestor(panel).Transform(new Point(0, 0));

            Picture picture = Picture.Read(path);

            picture.Width.Should().Be((int)Math.Ceiling(panel.ActualWidth),
                "the picture is the control, so it has the control's size");
            picture.Height.Should().Be((int)Math.Ceiling(panel.ActualHeight));

            var key = new Int32Rect((int)at.X, (int)at.Y, (int)say.ActualWidth, (int)say.ActualHeight);

            // The key itself, not just the letters on it: a render aimed at the panel alone drew the
            // label and left the face of the button transparent (measured 155 painted pixels of 4,752).
            picture.BeyondBackgroundIn(key).Should().BeGreaterThan((int)(say.ActualWidth * say.ActualHeight) * 3 / 4,
                "the key the operator presses is part of the panel — a render aimed at the panel alone " +
                "left its whole input row as background (2026-11-14)");
        });

    /// <summary>What a picture has to say: its size, how much of it was painted, and how much of that is not the background.</summary>
    /// <remarks>
    /// <see cref="Painted"/> is the alpha a pixel needs before it counts as painted. A render of a whole
    /// control can leave a <b>ghost</b> where a control's content is missing — alpha 15 with white RGB,
    /// which a "not fully transparent" test counts as a drawn pixel (measured 2026-11-14: the lathe talk
    /// panel's missing input row carried 4,596 such pixels and passed the check it was meant to fail).
    /// </remarks>
    private sealed record Picture(int Width, int Height, int Opaque, int Total, int BeyondBackground)
    {
        /// <summary>The alpha a pixel needs before it counts as painted rather than as a ghost.</summary>
        private const int Painted = 128;

        private byte[] _pixels = [];
        private uint _background;

        public static Picture Read(string path)
        {
            using FileStream fs = File.OpenRead(path);
            BitmapSource frame = BitmapFrame.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var rgba = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);

            int stride = rgba.PixelWidth * 4;
            var buffer = new byte[stride * rgba.PixelHeight];
            rgba.CopyPixels(buffer, stride, 0);

            var counts = new Dictionary<uint, int>();
            int opaque = 0;
            for (int i = 0; i < buffer.Length; i += 4)
            {
                if (buffer[i + 3] < Painted) continue;
                opaque++;
                uint pixel = (uint)(buffer[i] | buffer[i + 1] << 8 | buffer[i + 2] << 16 | buffer[i + 3] << 24);
                counts[pixel] = counts.TryGetValue(pixel, out int seen) ? seen + 1 : 1;
            }

            // "The background" is the colour that covers the most pixels; anything else was drawn on it.
            uint background = counts.Count == 0 ? 0 : counts.MaxBy(count => count.Value).Key;

            return new Picture(rgba.PixelWidth, rgba.PixelHeight, opaque, rgba.PixelWidth * rgba.PixelHeight,
                               opaque - counts.GetValueOrDefault(background))
            {
                _pixels = buffer,
                _background = background,
            };
        }

        /// <summary>How many pixels of <paramref name="region"/> were painted with something else.</summary>
        /// <remarks>
        /// A transparent pixel is not "something else": the panel's own background shows through it, so
        /// it counts as the background, not as a drawn control.
        /// </remarks>
        public int BeyondBackgroundIn(Int32Rect region)
        {
            int painted = 0;

            for (int y = Math.Max(0, region.Y); y < Math.Min(Height, region.Y + region.Height); y++)
            {
                for (int x = Math.Max(0, region.X); x < Math.Min(Width, region.X + region.Width); x++)
                {
                    int at = (y * Width + x) * 4;

                    if (_pixels[at + 3] < Painted)
                        continue;

                    uint pixel = (uint)(_pixels[at] | _pixels[at + 1] << 8 | _pixels[at + 2] << 16 | _pixels[at + 3] << 24);

                    if (pixel != _background)
                        painted++;
                }
            }

            return painted;
        }
    }
}
