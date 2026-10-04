using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using GrblPilot.Avalonia.App.Features.ToolWindows;
using GrblPilot.Core.Grbl;
using GrblPilot.UI.Features.ToolWindows;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Pins the calibration wizard's view wiring: the axis combo drives the ViewModel and every button
/// reaches a command (docs/feature-modules-redesign.md — a view that stopped rendering or a dead
/// button must fail the build, not the user).
/// </summary>
public class StepperCalibrationViewTests
{
    private static (Window Host, StepperCalibrationViewModel ViewModel) ShowView()
    {
        var viewModel = new StepperCalibrationViewModel(Substitute.For<IGrblProtocol>());
        var host = new Window
        {
            Content = new StepperCalibrationView { DataContext = viewModel },
            Width = 460,
            Height = 420,
        };
        host.Show();
        return (host, viewModel);
    }

    [AvaloniaFact]
    public void TheAxesCombo_ListsTheSixAxes_AndWritesTheSelectionBack()
    {
        (Window host, StepperCalibrationViewModel viewModel) = ShowView();

        ComboBox axes = host.GetLogicalDescendants().OfType<ComboBox>().Single();

        axes.ItemCount.Should().Be(6, "X, Y, Z, A, B and C can be calibrated");
        axes.SelectedItem.Should().Be("X", "the combo shows the ViewModel's selection");

        axes.SelectedIndex = 2; // Z
        viewModel.SelectedAxis.Should().Be("Z", "a user selection must reach the ViewModel");
        viewModel.SettingIndex.Should().Be(102, "Z's steps/mm is $102");
    }

    [AvaloniaFact]
    public void EveryButton_ReachesACommand()
    {
        (Window host, _) = ShowView();

        var commands = host.GetLogicalDescendants().OfType<Button>()
            .Select(button => button.Command)
            .ToList();

        commands.Should().HaveCount(4, "read, jog +, jog - and save");
        commands.Should().NotContainNulls(
            "a button the operator can press must be wired to something");
    }
}
