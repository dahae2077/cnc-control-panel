using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Macros;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The macro editor: it edits copies (what is stored changes only on Save), the fields follow the
/// selected macro, and a save that failed says so rather than looking like it worked.
/// </summary>
public class MacroEditorViewModelTests
{
    private static MacroEditorViewModel Create(out InMemoryMacroStore store, params Macro[] stored)
    {
        store = InMemoryMacroStore.Holding(stored);
        return new MacroEditorViewModel(store, Substitute.For<IDiagnosticsService>());
    }

    private static MacroEditorViewModel Create(IMacroStore store) =>
        new(store, Substitute.For<IDiagnosticsService>());

    [Fact]
    public void Open_TakesACopy_OfWhatIsStored()
    {
        var editor = Create(out InMemoryMacroStore store,
            new Macro { Name = "Home", Code = "G28" });

        editor.Open();

        editor.Macros.Should().ContainSingle().Which.Name.Should().Be("Home");
        editor.SelectedMacro.Should().BeSameAs(editor.Macros[0]);
        editor.HasSelection.Should().BeTrue();

        // Typing in the dialog is not a change to the stored set until Save.
        editor.SelectedMacro!.Name = "Home all axes";

        store.Load()[0].Name.Should().Be("Home",
            "the editor works on copies, so closing without saving changes nothing");
    }

    [Fact]
    public void WithNothingStored_NothingIsSelected_AndRemoveIsNotOffered()
    {
        var editor = Create(out _);

        editor.Open();

        editor.Macros.Should().BeEmpty();
        editor.HasSelection.Should().BeFalse();
        editor.RemoveMacroCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void AddMacro_AddsAndSelectsIt()
    {
        var editor = Create(out _);
        editor.Open();

        editor.AddMacroCommand.Execute(null);

        editor.Macros.Should().ContainSingle();
        editor.SelectedMacro.Should().BeSameAs(editor.Macros[0]);
        editor.SelectedMacro!.Name.Should().NotBeNullOrWhiteSpace(
            "a macro with no name is a blank button on the panel");
        editor.RemoveMacroCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void RemoveMacro_LeavesTheOperatorOnTheNextOne()
    {
        var editor = Create(out _,
            new Macro { Name = "One", Code = "G0 X0" },
            new Macro { Name = "Two", Code = "G0 Y0" },
            new Macro { Name = "Three", Code = "G0 Z0" });

        editor.Open();
        editor.SelectedMacro = editor.Macros[1];

        editor.RemoveMacroCommand.Execute(null);

        editor.Macros.Select(macro => macro.Name).Should().Equal("One", "Three");
        editor.SelectedMacro!.Name.Should().Be("Three", "the one that took its place is what is edited next");

        editor.RemoveMacroCommand.Execute(null);
        editor.RemoveMacroCommand.Execute(null);

        editor.Macros.Should().BeEmpty();
        editor.HasSelection.Should().BeFalse();
    }

    [Fact]
    public void Save_WritesTheWholeSet_NumberedForThePanel()
    {
        var editor = Create(out InMemoryMacroStore store,
            new Macro { Name = "Home", Code = "G28" });

        editor.Open();
        editor.AddMacroCommand.Execute(null);
        editor.SelectedMacro!.Name = "Spindle off";
        editor.SelectedMacro.Code = "M5";
        editor.SelectedMacro.ConfirmOnExecute = false;

        editor.SaveMacrosCommand.Execute(null);

        IReadOnlyList<Macro> saved = store.Load();
        saved.Select(macro => macro.Name).Should().Equal("Home", "Spindle off");
        saved.Select(macro => macro.Id).Should().Equal(1, 2);
        saved[1].Code.Should().Be("M5");
        saved[1].ConfirmOnExecute.Should().BeFalse();
        editor.StatusMessage.Should().NotBeNullOrWhiteSpace("the operator has to see that it was saved");
    }

    /// <summary>
    /// A save that cannot be written must not look like one that was: the set on the machine stays what
    /// it was, and the dialog says so where the operator is looking.
    /// </summary>
    [Fact]
    public void AFailedSave_IsReported_AndTheStoredSetIsLeftAlone()
    {
        var store = Substitute.For<IMacroStore>();
        store.Load().Returns([new Macro { Name = "Home", Code = "G28" }]);
        store.When(s => s.Save(Arg.Any<IReadOnlyList<Macro>>()))
             .Do(_ => throw new IOException("the disk is full"));

        var editor = Create(store);
        editor.Open();
        editor.SelectedMacro!.Name = "Home all axes";

        editor.SaveMacrosCommand.Execute(null);

        editor.StatusMessage.Should().Contain("저장", "a failed save has to say so");
        editor.StatusMessage.Should().Contain("the disk is full");
        store.Load()[0].Name.Should().Be("Home");
    }

    [Fact]
    public void Close_ClosesTheDialog()
    {
        var editor = Create(out _);
        bool closed = false;
        editor.OnClose = () => closed = true;

        editor.CloseCommand.Execute(null);

        closed.Should().BeTrue();
    }
}
