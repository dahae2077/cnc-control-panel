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

    /// <summary>What a picture has to say: its size, how much of it was painted, and how much of that is not the background.</summary>
    private sealed record Picture(int Width, int Height, int Opaque, int Total, int BeyondBackground)
    {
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
                if (buffer[i + 3] == 0) continue;
                opaque++;
                uint pixel = (uint)(buffer[i] | buffer[i + 1] << 8 | buffer[i + 2] << 16 | buffer[i + 3] << 24);
                counts[pixel] = counts.TryGetValue(pixel, out int seen) ? seen + 1 : 1;
            }

            // "The background" is the colour that covers the most pixels; anything else was drawn on it.
            int background = counts.Count == 0 ? 0 : counts.Values.Max();
            return new Picture(rgba.PixelWidth, rgba.PixelHeight, opaque, rgba.PixelWidth * rgba.PixelHeight, opaque - background);
        }
    }
}
