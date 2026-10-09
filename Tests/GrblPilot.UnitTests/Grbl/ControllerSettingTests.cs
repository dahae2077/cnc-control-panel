using System.ComponentModel;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Grbl;

/// <summary>
/// The settings model's edit contract: what counts as a change against what the controller reported.
/// The settings panel writes back only what the operator changed, so "changed" has to mean
/// "differs from the value the controller gave us" — not "the setter was called", which is what made
/// a freshly loaded table look entirely edited.
/// </summary>
public class ControllerSettingTests
{
    [Fact]
    public void SettingBuiltFromTheController_IsNotDirty()
    {
        var setting = new ControllerSetting(100, "800.000");

        setting.IsDirty.Should().BeFalse();
        setting.LoadedValue.Should().Be("800.000");
    }

    [Fact]
    public void Value_ChangedFromWhatTheControllerReported_IsDirty()
    {
        var setting = new ControllerSetting(100, "800.000");

        setting.Value = "900.000";

        setting.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void Value_RevertedToWhatTheControllerReported_IsNotDirty()
    {
        var setting = new ControllerSetting(100, "800.000");

        setting.Value = "900.000";
        setting.Value = "800.000";

        setting.IsDirty.Should().BeFalse(
            "the row is back at the controller's value, so there is nothing to write");
    }

    [Fact]
    public void AcceptChanges_TakesTheValueInHand()
    {
        var setting = new ControllerSetting(100, "800.000");
        setting.Value = "900.000";

        setting.AcceptChanges();

        setting.IsDirty.Should().BeFalse();
        setting.LoadedValue.Should().Be("900.000");

        // What the row now measures against is the accepted value, so going back to the original is
        // itself a change.
        setting.Value = "800.000";

        setting.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void Value_Change_AnnouncesIt()
    {
        var setting = new ControllerSetting(100, "800.000");
        var changed = new List<string?>();
        ((INotifyPropertyChanged)setting).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        setting.Value = "900.000";

        changed.Should().Contain(nameof(ControllerSetting.Value));
        changed.Should().Contain(nameof(ControllerSetting.IsDirty),
            "the settings panel's Save button follows the dirty state, which is what the row announces");
    }

    [Fact]
    public void Value_SetToTheSameText_AnnouncesNothing()
    {
        var setting = new ControllerSetting(100, "800.000");
        var changed = new List<string?>();
        ((INotifyPropertyChanged)setting).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        setting.Value = "800.000";

        changed.Should().BeEmpty();
    }

    [Fact]
    public void MarkForWrite_KeepsARowReadOutOfAFileAChange()
    {
        var fromFile = new ControllerSetting(200, "1.000");

        fromFile.MarkForWrite();

        fromFile.IsDirty.Should().BeTrue("the controller has no value of its own for this row");

        // Typing whatever the row already holds does not make it clean — there is nothing for it to
        // match against, so it stays a change until it has been written.
        fromFile.Value = "2.000";
        fromFile.Value = "1.000";

        fromFile.IsDirty.Should().BeTrue();

        fromFile.AcceptChanges();

        fromFile.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void Clone_CarriesTheMetadataAndTheClearedBaseline()
    {
        var setting = new ControllerSetting(110, "1000.000")
        {
            GroupId = 1,
            GroupName = "Work area",
            Name = "X max rate",
            EnglishName = "X max rate",
            Unit = "mm/min",
            Format = "###0.000",
            Min = 1,
            Max = 5000,
            RebootRequired = true,
            AllowNull = false,
        };

        ControllerSetting copy = setting.Clone();

        copy.Id.Should().Be(110);
        copy.Value.Should().Be("1000.000");
        copy.LoadedValue.Should().Be("1000.000");
        copy.IsDirty.Should().BeFalse();
        copy.GroupName.Should().Be("Work area");
        copy.Name.Should().Be("X max rate");
        copy.Unit.Should().Be("mm/min");
        copy.Format.Should().Be("###0.000");
        copy.Min.Should().Be(1);
        copy.Max.Should().Be(5000);
        copy.RebootRequired.Should().BeTrue();

        // A copy is what the panel edits: changing it must not touch what it was copied from, which
        // is the object the controller's answer is cached in.
        copy.Value = "2000.000";
        setting.Value.Should().Be("1000.000");
        setting.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void SettingWithoutMetadata_HasNoRange()
    {
        // A setting the controller reported a value for but no $ES line: there is no range to check,
        // so a validation that read Min/Max as 0 would reject every value.
        var setting = new ControllerSetting(105, "10.000");

        setting.Min.Should().Be(double.NaN);
        setting.Max.Should().Be(double.NaN);
    }
}
