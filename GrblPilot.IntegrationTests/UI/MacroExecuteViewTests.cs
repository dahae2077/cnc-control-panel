using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Avalonia.App.Features.Macros;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The macro button template reaches the ViewModel command through a compiled
/// <c>$parent</c> binding; these tests pin that wiring down so it cannot silently
/// degrade into a dead button. The edit button must follow the host capability flag
/// (<see cref="IMacroEditorService.IsAvailable"/>) instead of doing nothing on click.
/// </summary>
public class MacroExecuteViewTests
{
    private static (Window Host, MacroExecuteViewModel ViewModel, IGrblProtocol Grbl) ShowView(
        IMacroEditorService? macroEditor = null)
    {
        var grbl = Substitute.For<IGrblProtocol>();
        var viewModel = new MacroExecuteViewModel(
            grbl,
            Substitute.For<IMessageBoxService>(),
            macroEditor ?? Substitute.For<IMacroEditorService>());
        viewModel.LoadMacros(
        [
            new Macro { Id = 1, Name = "Home", Code = "G28", ConfirmOnExecute = false },
        ]);

        var host = new Window
        {
            Content = new MacroExecuteView { DataContext = viewModel },
            Width = 420,
            Height = 320,
        };
        host.Show();
        return (host, viewModel, grbl);
    }

    private static Button ButtonWith(Window host, string content) =>
        host.GetLogicalDescendants()
            .OfType<Button>()
            .Single(b => (b.Content as string) == content);

    [AvaloniaFact]
    public void MacroButton_Binds_Command_And_Parameter()
    {
        var (host, viewModel, _) = ShowView();

        var button = ButtonWith(host, "Home");

        button.Command.Should().NotBeNull("the item template must resolve the ViewModel command");
        button.CommandParameter.Should().BeSameAs(viewModel.Macros[0]);
    }

    [AvaloniaFact]
    public async Task Executing_MacroButton_Sends_Macro_Code()
    {
        var (host, viewModel, grbl) = ShowView();

        var button = ButtonWith(host, "Home");
        await ((IAsyncRelayCommand)button.Command!).ExecuteAsync(button.CommandParameter);

        await grbl.Received(1).SendLineAsync("G28", Arg.Any<CancellationToken>());
        viewModel.Macros.Should().HaveCount(1);
    }

    [AvaloniaFact]
    public void EditButton_IsDisabled_WhenHostHasNoMacroEditor()
    {
        var (host, viewModel, _) = ShowView(); // substitute reports IsAvailable = false

        viewModel.CanEditMacros.Should().BeFalse();
        ButtonWith(host, "Edit").IsEnabled.Should().BeFalse(
            "a host without a macro editor must not offer a button that does nothing");
    }

    [AvaloniaFact]
    public void EditButton_IsEnabled_And_OpensEditor_WhenHostSupportsIt()
    {
        var editor = Substitute.For<IMacroEditorService>();
        editor.IsAvailable.Returns(true);

        var (host, viewModel, _) = ShowView(editor);

        viewModel.CanEditMacros.Should().BeTrue();
        ButtonWith(host, "Edit").IsEnabled.Should().BeTrue();

        viewModel.EditMacrosCommand.Execute(null);
        editor.Received(1).ShowEditor(viewModel.Macros);
    }
}
