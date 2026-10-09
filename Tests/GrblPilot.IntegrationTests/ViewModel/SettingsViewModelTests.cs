using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The controller settings panel's contract: what counts as a change, what Save writes, what Save
/// refuses, that the panel never types into the list the controller's answer is cached in, and that
/// export / import really go through a file.
/// </summary>
/// <remarks>
/// Measured against the panel as shipped before: loading a dump marked every row changed while the
/// Save button stayed disabled, so the operator could edit settings and never write them; the rows
/// <em>were</em> the cached objects, so "restore" read back the edit; and export filled a string
/// nobody showed while import took a parameter the view never passed, so both buttons did nothing.
/// </remarks>
public class SettingsViewModelTests : IDisposable
{
    private readonly IControllerSettings _controller = Substitute.For<IControllerSettings>();
    private readonly ICommunicationService _link = Substitute.For<ICommunicationService>();
    private readonly IFileDialogService _files = Substitute.For<IFileDialogService>();

    /// <summary>What the controller answers with; the panel must never write into it.</summary>
    private readonly List<ControllerSetting> _reported = new();

    /// <summary>Where the export tests write; removed when the test finishes.</summary>
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "grblpilot-settings-tests", Guid.NewGuid().ToString("N"));

    public SettingsViewModelTests()
    {
        Directory.CreateDirectory(_directory);

        _controller.GetIdentityAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ControllerIdentity?>(null));
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<ControllerSetting>>(_reported));
        _controller.ImportSettings(Arg.Any<string>()).Returns(_ => new List<ControllerSetting>());
        _controller.ExportSettings(Arg.Any<IEnumerable<ControllerSetting>>(), Arg.Any<ControllerIdentity?>())
            .Returns(call => string.Join(Environment.NewLine,
                call.Arg<IEnumerable<ControllerSetting>>().Select(setting => setting.ToString())));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static ControllerSetting Setting(int id, string value) => new(id, value);

    private string PathIn(string name) => Path.Combine(_directory, name);

    /// <summary>A panel that has read the given settings off the controller.</summary>
    private async Task<SettingsViewModel> LoadedAsync(params ControllerSetting[] settings)
    {
        _reported.Clear();
        _reported.AddRange(settings);

        var panel = new SettingsViewModel(_controller, _link, _files);
        await panel.LoadSettingsCommand.ExecuteAsync(null);

        return panel;
    }

    [Fact]
    public async Task Load_LeavesNothingMarkedAsAChange()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"), Setting(110, "1000.000"));

        panel.Settings.Should().HaveCount(2);
        panel.Settings.Should().OnlyContain(setting => !setting.IsDirty);
        panel.HasUnsavedChanges.Should().BeFalse();
    }

    [Fact]
    public async Task EditingARow_EnablesSave_AndSaveWritesThatRowAlone()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"), Setting(110, "1000.000"));

        panel.Settings[0].Value = "900.000";

        panel.HasUnsavedChanges.Should().BeTrue(
            "an edit is what the Save button follows — the defect was that nothing made it live");

        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.Received(1).SaveSettingAsync(100, 900.000, Arg.Any<CancellationToken>());
        await _controller.DidNotReceive()
            .SaveSettingAsync(110, Arg.Any<double>(), Arg.Any<CancellationToken>());

        panel.Settings.Should().OnlyContain(setting => !setting.IsDirty);
        panel.HasUnsavedChanges.Should().BeFalse();
    }

    [Fact]
    public async Task Save_WithNothingChanged_WritesNothing()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"));

        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.DidNotReceive()
            .SaveSettingAsync(Arg.Any<int>(), Arg.Any<double>(), Arg.Any<CancellationToken>());
        panel.StatusMessage.Should().Contain("No changes");
    }

    [Fact]
    public async Task Save_RefusesAValueOutsideTheRangeTheControllerPublished()
    {
        ControllerSetting bounded = Setting(110, "800.000");
        bounded.Min = 1;
        bounded.Max = 5000;

        SettingsViewModel panel = await LoadedAsync(bounded);
        panel.Settings[0].Value = "9999.000";

        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.DidNotReceive()
            .SaveSettingAsync(Arg.Any<int>(), Arg.Any<double>(), Arg.Any<CancellationToken>());

        panel.StatusMessage.Should().Contain("$110").And.Contain("maximum");
        panel.HasUnsavedChanges.Should().BeTrue("the row was not written, so it is still a change");
    }

    [Fact]
    public async Task Save_WithNoRangePublished_AcceptsAnyNumber()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(110, "800.000"));
        panel.Settings[0].Value = "-25.500";

        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.Received(1).SaveSettingAsync(110, -25.500, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_AsksTheControllerAgain_AndDiscardsTheEdit()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"));

        panel.Settings[0].Value = "900.000";
        await panel.RestoreCommand.ExecuteAsync(null);

        panel.Settings[0].Value.Should().Be("800.000",
            "restore reads the controller, not what was typed into the panel");
        panel.HasUnsavedChanges.Should().BeFalse();
        await _controller.Received(2).LoadSettingsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EditingThePanel_DoesNotMoveTheValueTheControllerReported()
    {
        ControllerSetting reported = Setting(100, "800.000");

        SettingsViewModel panel = await LoadedAsync(reported);
        panel.Settings[0].Should().NotBeSameAs(reported,
            "the protocol caches that list for the whole link and the machine model reads it");

        panel.Settings[0].Value = "900.000";

        reported.Value.Should().Be("800.000");
        reported.IsDirty.Should().BeFalse();
    }

    // ── Export / Import ─────────────────────────────────

    [Fact]
    public async Task Export_WritesThePanelsSettingsToTheFileTheOperatorPicked()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"), Setting(110, "1000.000"));

        string path = PathIn("backup.txt");
        _files.SaveFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(path);

        panel.ExportSettingsCommand.Execute(null);

        File.Exists(path).Should().BeTrue("the export button must write a file, not a string nobody sees");
        string text = await File.ReadAllTextAsync(path);
        text.Should().Contain("$100=800.000").And.Contain("$110=1000.000");
        panel.StatusMessage.Should().Contain("Exported");
    }

    [Fact]
    public async Task Export_WhenTheOperatorCancels_WritesNothing()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"));
        _files.SaveFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns((string?)null);

        panel.ExportSettingsCommand.Execute(null);

        Directory.GetFiles(_directory).Should().BeEmpty();
        panel.StatusMessage.Should().Contain("cancelled");
    }

    [Fact]
    public async Task Import_ReadsTheChosenFile_AndMarksWhatTheControllerDoesNotList()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"));

        _controller.ImportSettings(Arg.Any<string>()).Returns(_ => new List<ControllerSetting>
        {
            Setting(100, "900.000"),
            Setting(200, "1.000"),
        });

        string path = PathIn("restore.txt");
        await File.WriteAllTextAsync(path, string.Join(Environment.NewLine, "$100=900.000", "$200=1.000"));
        _files.OpenFile(Arg.Any<string>(), Arg.Any<string>()).Returns(path);

        panel.ImportSettingsCommand.Execute(null);

        panel.Settings.Should().HaveCount(2);
        panel.Settings[0].Value.Should().Be("900.000",
            "the file's value lands in the panel as a change, not in the controller");
        panel.Settings[1].Id.Should().Be(200);
        panel.Settings.Should().OnlyContain(setting => setting.IsDirty);
        panel.HasUnsavedChanges.Should().BeTrue();
        panel.StatusMessage.Should().Contain("restore.txt");
    }

    [Fact]
    public async Task Import_WhenTheOperatorCancels_ChangesNothing()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"));
        _files.OpenFile(Arg.Any<string>(), Arg.Any<string>()).Returns((string?)null);

        panel.ImportSettingsCommand.Execute(null);

        panel.Settings.Should().HaveCount(1);
        panel.HasUnsavedChanges.Should().BeFalse();
        panel.StatusMessage.Should().Contain("cancelled");
    }

    [Fact]
    public void WithoutAFileDialog_TheFileButtonsSaySo()
    {
        var panel = new SettingsViewModel(_controller, _link);

        panel.CanUseFiles.Should().BeFalse(
            "a head with no file dialog cannot export or import, so the buttons must not look live");
    }

    // ── Find ────────────────────────────────────────────

    [Fact]
    public async Task Filter_ShowsTheRowsItIsLookingFor()
    {
        SettingsViewModel panel = await LoadedAsync(
            Named(110, "800.000", "X max rate", "Work area"),
            Named(111, "800.000", "Y max rate", "Work area"),
            Named(0, "10.000", "Step pulse time", "Motor control"));

        panel.Filter = "max rate";

        panel.SettingGroups.Should().ContainSingle();
        panel.SettingGroups[0].Settings.Should().HaveCount(2);
        panel.HasMatches.Should().BeTrue();
        panel.Settings.Should().HaveCount(3,
            "the search narrows the list; the table behind it is what Save walks");
    }

    [Fact]
    public async Task Filter_FindsARowByItsNumber()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(110, "800.000"), Setting(0, "10.000"));

        panel.Filter = "110";

        panel.SettingGroups.SelectMany(group => group.Settings).Should().ContainSingle()
            .Which.Id.Should().Be(110);
    }

    [Fact]
    public async Task Filter_WithNothingMatching_SaysSo()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(110, "800.000"));

        panel.Filter = "nothing here";

        panel.SettingGroups.Should().BeEmpty();
        panel.HasMatches.Should().BeFalse();
    }

    [Fact]
    public async Task Filter_HidesARowFromTheList_ButNotFromSave()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(110, "800.000"), Setting(0, "10.000"));

        panel.Settings[0].Value = "20.000";     // $0, which the search below hides
        panel.Filter = "110";

        panel.SettingGroups.SelectMany(group => group.Settings).Should().ContainSingle()
            .Which.Id.Should().Be(110);

        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.Received(1).SaveSettingAsync(0, 20.000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClearingTheFilter_ShowsEveryRowAgain()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(110, "800.000"), Setting(0, "10.000"));
        panel.Filter = "110";

        panel.Filter = string.Empty;

        panel.SettingGroups.SelectMany(group => group.Settings).Should().HaveCount(2);
        panel.HasMatches.Should().BeTrue();
    }

    private static ControllerSetting Named(int id, string value, string name, string group) =>
        new(id, value) { Name = name, EnglishName = name, GroupName = group };
}
