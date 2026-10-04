/*
 * MacroEditorViewModelTests.cs - part of ioSender Integration Tests
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using GrblPilot.Core.GCode;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.IntegrationTests.ViewModel;

public class MacroEditorViewModelTests
{
    private static Macro CreateMacro(int id, string name, string code = "G0 X0", bool confirm = true)
        => new() { Id = id, Name = name, Code = code, ConfirmOnExecute = confirm };

    // ── LoadMacros ───────────────────────────────────────

    [Fact]
    public void LoadMacros_ShouldPopulateCollectionAndSelectFirst()
    {
        var vm = new MacroEditorViewModel();
        var macros = new[] { CreateMacro(1, "M1"), CreateMacro(2, "M2") };

        vm.LoadMacros(macros);

        vm.Macros.Should().HaveCount(2);
        vm.SelectedMacro.Should().Be(vm.Macros[0]);
        vm.Code.Should().Be("G0 X0");
        vm.ConfirmOnExecute.Should().BeTrue();
    }

    [Fact]
    public void LoadMacros_EmptyList_ShouldClearAndSelectNothing()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });
        vm.LoadMacros(Array.Empty<Macro>());

        vm.Macros.Should().BeEmpty();
        vm.SelectedMacro.Should().BeNull();
    }

    // ── CanAdd / CanEdit / CanDelete ─────────────────────

    [Fact]
    public void CanAdd_NoSelectionAndUnderLimit_ShouldBeTrue()
    {
        var vm = new MacroEditorViewModel();
        vm.CanAdd.Should().BeTrue();
    }

    [Fact]
    public void CanAdd_WhenSelected_ShouldBeFalse()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });

        vm.CanAdd.Should().BeFalse();
    }

    [Fact]
    public void CanAdd_AtMaxLimit_ShouldBeFalse()
    {
        var vm = new MacroEditorViewModel();
        var macros = Enumerable.Range(1, MacroEditorViewModel.MaxMacros)
            .Select(i => CreateMacro(i, $"M{i}"))
            .ToList();
        vm.LoadMacros(macros);
        vm.SelectedMacro = null; // deselect

        vm.CanAdd.Should().BeFalse();
    }

    [Fact]
    public void CanEdit_WhenSelected_ShouldBeTrue()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });

        vm.CanEdit.Should().BeTrue();
    }

    [Fact]
    public void CanEdit_WhenNothingSelected_ShouldBeFalse()
    {
        var vm = new MacroEditorViewModel();
        vm.CanEdit.Should().BeFalse();
    }

    [Fact]
    public void CanDelete_WhenSelectedAndMultiple_ShouldBeTrue()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1"), CreateMacro(2, "M2") });

        vm.CanDelete.Should().BeTrue();
    }

    [Fact]
    public void CanDelete_LastRemaining_ShouldBeFalse()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });

        vm.CanDelete.Should().BeFalse();
    }

    // ── AddMacroCommand ──────────────────────────────────

    [Fact]
    public void AddMacro_ShouldCreateAndSelectNewMacro()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1", "G0 X10") });
        vm.SelectedMacro = null; // deselect so CanAdd is true

        vm.AddMacroCommand.Execute(null);

        vm.Macros.Should().HaveCount(2);
        vm.SelectedMacro.Should().Be(vm.Macros[1]);
        vm.SelectedMacro!.Id.Should().Be(2); // maxId + 1
        vm.SelectedMacro!.Name.Should().BeEmpty();
        vm.SelectedMacro!.Code.Should().BeEmpty();
        vm.ConfirmOnExecute.Should().BeTrue();
    }

    [Fact]
    public void AddMacro_WhenCanAddFalse_ShouldDoNothing()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") }); // auto-selects, so CanAdd=false

        vm.AddMacroCommand.Execute(null);

        vm.Macros.Should().HaveCount(1);
    }

    // ── DeleteMacroCommand ───────────────────────────────

    [Fact]
    public void DeleteMacro_ShouldRemoveAndSelectNeighbor()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1"), CreateMacro(2, "M2"), CreateMacro(3, "M3") });
        vm.SelectedMacro = vm.Macros[1]; // M2

        vm.DeleteMacroCommand.Execute(null);

        vm.Macros.Should().HaveCount(2);
        vm.SelectedMacro.Should().Be(vm.Macros[1]); // M3 (shifted)
        vm.SelectedMacro!.Id.Should().Be(3);
    }

    [Fact]
    public void DeleteMacro_WhenCannotDelete_ShouldDoNothing()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });

        vm.DeleteMacroCommand.Execute(null);

        vm.Macros.Should().HaveCount(1);
    }

    // ── OkCommand ────────────────────────────────────────

    [Fact]
    public void Ok_ShouldSetDialogResultTrueAndRequestClose()
    {
        var vm = new MacroEditorViewModel();
        bool closed = false;
        vm.RequestClose = () => closed = true;
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });

        vm.OkCommand.Execute(null);

        vm.DialogResult.Should().BeTrue();
        closed.Should().BeTrue();
    }

    [Fact]
    public void Ok_WithEmptyCode_ShouldDeleteSelectedMacro()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1", "G0 X10"), CreateMacro(2, "M2") });
        vm.SelectedMacro = vm.Macros[0];
        vm.Code = string.Empty; // set via ViewModel property to trigger sync

        vm.OkCommand.Execute(null);

        vm.Macros.Should().HaveCount(1);
        vm.DialogResult.Should().BeTrue();
    }

    // ── CancelCommand ────────────────────────────────────

    [Fact]
    public void Cancel_ShouldSetDialogResultFalseAndRequestClose()
    {
        var vm = new MacroEditorViewModel();
        bool closed = false;
        vm.RequestClose = () => closed = true;
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });

        vm.CancelCommand.Execute(null);

        vm.DialogResult.Should().BeFalse();
        closed.Should().BeTrue();
    }

    [Fact]
    public void Cancel_ShouldRollbackUnsavedAddition()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1") });
        vm.SelectedMacro = null; // deselect so CanAdd is true
        vm.AddMacroCommand.Execute(null);

        vm.CancelCommand.Execute(null);

        vm.Macros.Should().HaveCount(1); // added macro rolled back
        vm.DialogResult.Should().BeFalse();
    }

    // ── Code sync ────────────────────────────────────────

    [Fact]
    public void CodeSetter_ShouldSyncToSelectedMacro()
    {
        var vm = new MacroEditorViewModel();
        var macro = CreateMacro(1, "M1", "G0 X10");
        vm.LoadMacros(new[] { macro });

        vm.Code = "G1 Y20 F100";

        macro.Code.Should().Be("G1 Y20 F100");
    }

    [Fact]
    public void SelectedMacroChanged_ShouldUpdateCodeAndConfirm()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1", "G0 X10", true), CreateMacro(2, "M2", "G1 Y20", false) });

        vm.SelectedMacro = vm.Macros[1]; // M2

        vm.Code.Should().Be("G1 Y20");
        vm.ConfirmOnExecute.Should().BeFalse();
    }

    // ── LastMacro ────────────────────────────────────────

    [Fact]
    public void LastMacro_ShouldTrackPreviousSelection()
    {
        var vm = new MacroEditorViewModel();
        vm.LoadMacros(new[] { CreateMacro(1, "M1"), CreateMacro(2, "M2") });

        vm.LastMacro.Should().Be(vm.Macros[0]); // first selected

        vm.SelectedMacro = vm.Macros[1]; // switch to M2

        vm.LastMacro.Should().Be(vm.Macros[1]);
    }
}
