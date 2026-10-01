using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using ioSender.Avalonia.App.Views;

namespace ioSender.IntegrationTests.UI;

/// <summary>
/// The SD card tab is a stub. Its buttons used to be enabled while wired to nothing, so a
/// click silently did nothing (docs/avalonia-app-review.md, finding B-1). They must stay
/// disabled until the feature is implemented.
/// </summary>
public class SDCardViewTests
{
    [AvaloniaFact]
    public void Buttons_AreDisabled_BecauseTheFeatureIsNotImplemented()
    {
        var host = new Window { Content = new SDCardView(), Width = 700, Height = 520 };
        host.Show();

        var buttons = host.GetLogicalDescendants().OfType<Button>().ToList();

        buttons.Should().NotBeEmpty("the SD card screen declares its controls");
        buttons.Should().OnlyContain(b => !b.IsEnabled,
            "an enabled button that does nothing is indistinguishable from a broken one");
    }
}
