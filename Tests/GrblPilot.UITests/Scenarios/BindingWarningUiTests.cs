/*
 * BindingWarningUiTests.cs - part of GrblPilot UI tests
 *
 * Guards the guard: proves the binding-warning collector really observes a broken binding, so the
 * per-scenario assertion in UiTestBase (and the tests that rely on it) cannot pass vacuously
 * (docs/avalonia-app-review.md, finding C-1).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>The collector behind the "no binding warnings" assertion in every scenario.</summary>
public sealed class BindingWarningUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void ABrokenBinding_IsObserved()
    {
        // A deliberately broken path on a window of its own: this must NOT go through RunScenario,
        // whose whole point is to fail when warnings appear.
        UiPlatform.Run(() =>
        {
            BindingWarnings.Start();
            BindingWarnings.Clear();

            var text = new TextBlock();
            text.SetBinding(TextBlock.TextProperty, new Binding("ThisPropertyDoesNotExist"));

            var window = new Window
            {
                Content = text,
                DataContext = new object(),
                ShowActivated = false,
                ShowInTaskbar = false,
            };

            window.Show();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

            IReadOnlyList<string> warnings = BindingWarnings.Messages;
            window.Close();

            warnings.Should().NotBeEmpty(
                "the collector must see a binding that cannot resolve, or every scenario's " +
                "'no binding warnings' check is worthless");

            Output.WriteLine($"observed: {warnings[0]}");
        });
    }
}
