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
        SettingsViewModel panel = await LoadedAsync(Setting(100, "800.000"));
        panel.Settings[0].Value = "-25.500";

        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.Received(1).SaveSettingAsync(100, -25.500, Arg.Any<CancellationToken>());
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

        panel.SettingGroups.Select(group => group.GroupName).Should().Equal("X Axis", "Y Axis");
        panel.SettingGroups.SelectMany(group => group.Settings).Should().HaveCount(2);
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

    [Fact]
    public async Task Load_BareSettings_AreEnrichedWithCatalogNameDescriptionAndUnit()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(0, "5.0"), Setting(4, "63"), Setting(5, "0"));

        panel.Settings[0].Name.Should().Be("Step pulse time");
        panel.Settings[0].Unit.Should().Be("µs");
        panel.Settings[0].Description.Should().NotBeNullOrWhiteSpace();
        panel.Settings[1].Name.Should().Be("Invert step enable");
        panel.Settings[2].Name.Should().Be("Invert limit pins");
    }

    [Fact]
    public async Task Localization_SwitchesNamesDescriptionsAndGroupsOnCultureChanged()
    {
        var localization = Substitute.For<ILocalizationService>();
        string current = "ko-KR";
        localization.CurrentCulture.Returns(_ => current);
        localization.GetString(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call =>
            {
                string key = call.ArgAt<string>(0);
                string fallback = call.ArgAt<string>(1);
                if (current == "ko-KR")
                {
                    return key switch
                    {
                        "Setting_0_Name" => "스텝 펄스 시간",
                        "Setting_0_Desc" => "스텝 펄스 폭 설명",
                        "Setting_Group_StepperCommon" => "모든 축 공통 (모터 타이밍)",
                        "Settings_Status_Loaded" => "{1}개 그룹에서 {0}개 설정을 불러왔습니다.",
                        _ => fallback,
                    };
                }

                return fallback;
            });

        _reported.Clear();
        _reported.Add(Setting(0, "5.0"));

        var panel = new SettingsViewModel(_controller, _link, _files, localization);
        await panel.LoadSettingsCommand.ExecuteAsync(null);

        panel.Settings[0].Name.Should().Be("스텝 펄스 시간");
        panel.Settings[0].Description.Should().Be("스텝 펄스 폭 설명");
        panel.SettingGroups[0].GroupName.Should().Be("모든 축 공통 (모터 타이밍)");
        panel.StatusMessage.Should().Be("1개 그룹에서 1개 설정을 불러왔습니다.");

        current = "en-US";
        localization.CultureChanged += Raise.Event<EventHandler<string>>(localization, "en-US");

        panel.Settings[0].Name.Should().Be("Step pulse time");
        panel.SettingGroups[0].GroupName.Should().Be("Common — All Axes (Motor Timing)");
        panel.StatusMessage.Should().Be("Loaded 1 settings in 1 groups.");
    }

    [Fact]
    public async Task Filter_MatchesDollarPrefixedIdAndDescription()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(0, "5.0"), Setting(110, "1000.0"));

        panel.Filter = "$0";
        panel.SettingGroups.SelectMany(g => g.Settings).Should().ContainSingle()
            .Which.Id.Should().Be(0);

        panel.Filter = "rapid travel";
        panel.SettingGroups.SelectMany(g => g.Settings).Should().ContainSingle()
            .Which.Id.Should().Be(110);
    }

    [Fact]
    public async Task CategoryTree_GroupsIntoTwoLevels_AndFiltersBySelectedNode()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(0, "5.0"),      // Motion -> Stepper
            Setting(110, "1000.0"), // Motion -> Axes
            Setting(20, "1"),       // SafetySignals -> Limits
            Setting(30, "12000"));  // Machining -> Spindle

        panel.CategoryTree.Should().NotContain(n => n.Key == "All");
        SettingCategoryNode motion = panel.CategoryTree.Single(n => n.Key == "Motion");
        motion.Count.Should().Be(2);
        motion.Children.Select(c => c.Key).Should().BeEquivalentTo(["Axes"]);

        // Top-level parent node has no page: selecting it is ignored and clears IsSelected
        SettingCategoryNode axes = motion.Children.Single(c => c.Key == "Axes");
        panel.SelectedCategory.Should().Be(axes);
        motion.IsSelected = true;
        motion.IsSelected.Should().BeFalse();
        panel.SelectedCategory.Should().Be(axes);

        // Unified Axes & Motors child node -> shows active axis tab + common stepper settings
        panel.IsAxisTabMode.Should().BeTrue();
        panel.SettingGroups.SelectMany(g => g.Settings).Select(s => s.Id)
            .Should().BeEquivalentTo([110, 0]);
        panel.SelectedCategoryTitle.Should().Contain("Axes");

        // Editing a setting flags its child and parent nodes as dirty
        panel.Settings.Single(s => s.Id == 110).Value = "1200.0";
        axes.HasDirty.Should().BeTrue();
        motion.HasDirty.Should().BeTrue();

        // Active search filter searches across all categories regardless of tree selection
        panel.Filter = "$30";
        panel.IsAxisTabMode.Should().BeFalse();
        panel.SettingGroups.SelectMany(g => g.Settings).Should().ContainSingle()
            .Which.Id.Should().Be(30);
    }

    [Fact]
    public async Task RowEditors_SupportBooleanBitmaskAndEnum_AndSyncBothWays()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(4, "5"),   // Axis bitmask: X(1) | Z(4)
            Setting(20, "1"),  // Boolean: Soft limits
            Setting(32, "2")); // Exclusive enum: Lathe mode

        var rows = new Dictionary<int, ControllerSettingRowViewModel>();
        foreach (SettingCategoryNode child in panel.CategoryTree.SelectMany(c => c.Children))
        {
            child.IsSelected = true;
            foreach (ControllerSettingRowViewModel row in panel.SettingGroups.SelectMany(g => g.Rows))
                rows[row.Id] = row;
        }

        // Bitmask row ($4=5 -> X and Z checked)
        rows[4].IsBitmaskOrEnumEditor.Should().BeTrue();
        var axisMask = rows[4].Bitmask!;
        axisMask.RawValue.Should().Be(5);
        axisMask.Options.Single(o => o.BitValue == 1).IsChecked.Should().BeTrue();
        axisMask.Options.Single(o => o.BitValue == 2).IsChecked.Should().BeFalse();
        axisMask.Options.Single(o => o.BitValue == 4).IsChecked.Should().BeTrue();

        // Toggle Y(2) on -> $4 becomes 7 and row becomes dirty
        axisMask.Options.Single(o => o.BitValue == 2).IsChecked = true;
        rows[4].Value.Should().Be("7");
        rows[4].IsDirty.Should().BeTrue();

        // Boolean row ($20=1 -> checked)
        rows[20].IsBooleanEditor.Should().BeTrue();
        rows[20].BoolValue.Should().BeTrue();
        rows[20].BoolValue = false;
        rows[20].Value.Should().Be("0");
        rows[20].IsDirty.Should().BeTrue();

        // Exclusive enum row ($32=2 -> Lathe checked; switching to Laser updates to 1)
        rows[32].IsBitmaskOrEnumEditor.Should().BeTrue();
        var modeEnum = rows[32].Bitmask!;
        modeEnum.IsExclusive.Should().BeTrue();
        modeEnum.Options.Single(o => o.BitValue == 2).IsChecked.Should().BeTrue();
        modeEnum.Options.Single(o => o.BitValue == 1).IsChecked = true;
        rows[32].Value.Should().Be("1");
        modeEnum.Options.Single(o => o.BitValue == 2).IsChecked.Should().BeFalse();
    }

    [Fact]
    public async Task DiscardChanges_RevertsAllPendingEdits_WithoutWritingToController()
    {
        ControllerSetting reported = Setting(4, "63");
        SettingsViewModel panel = await LoadedAsync(reported, Setting(20, "0"));

        var rows = new Dictionary<int, ControllerSettingRowViewModel>();
        foreach (SettingCategoryNode child in panel.CategoryTree.SelectMany(c => c.Children))
        {
            child.IsSelected = true;
            foreach (ControllerSettingRowViewModel row in panel.SettingGroups.SelectMany(g => g.Rows))
                rows[row.Id] = row;
        }
        var axisMask = rows[4].Bitmask!;
        axisMask.Options.Single(o => o.BitValue == 1).IsChecked = false; // 62
        rows[20].BoolValue = true;                                       // 1

        panel.HasUnsavedChanges.Should().BeTrue();

        panel.DiscardChanges();

        panel.HasUnsavedChanges.Should().BeFalse();
        rows[4].Value.Should().Be("63");
        axisMask.RawValue.Should().Be(63);
        rows[20].Value.Should().Be("0");
        rows[20].BoolValue.Should().BeFalse();
        reported.Value.Should().Be("63");
        await _controller.DidNotReceive()
            .SaveSettingAsync(Arg.Any<int>(), Arg.Any<double>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveBeforeCloseAsync_SavesEditsAndReturnsTrueWhenClean()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(20, "0"));
        ControllerSettingRowViewModel row = panel.SettingGroups.SelectMany(g => g.Rows).Single();

        row.BoolValue = true;
        bool canClose = await panel.SaveBeforeCloseAsync();

        canClose.Should().BeTrue();
        panel.HasUnsavedChanges.Should().BeFalse();
        await _controller.Received(1).SaveSettingAsync(20, 1.0, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AxesCategory_ShowsAxisTabs_AndFiltersPerSelectedTabWithCommonStepperSettings()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(0, "5"),
            Setting(100, "800"), Setting(101, "800"), Setting(102, "400"),
            Setting(110, "6000"), Setting(111, "5000"), Setting(112, "2000"),
            Setting(120, "300"), Setting(121, "300"), Setting(122, "200"),
            Setting(103, "100"), Setting(113, "1000"));

        SettingCategoryNode axes = panel.CategoryTree
            .Single(c => c.Key == "Motion")
            .Children.Single(c => c.Key == "Axes");
        axes.IsSelected = true;

        panel.IsAxisTabMode.Should().BeTrue();
        panel.AxisTabs.Select(t => t.Letter).Should().Equal("X", "Y", "Z", "A");

        // Default tab is X -> shows X axis group first, then common all-axes Stepper Timing group
        panel.SelectedAxisTab!.Letter.Should().Be("X");
        panel.SettingGroups.Select(g => g.GroupName).Should().Equal("X Axis", "Common — All Axes (Motor Timing)");
        panel.SettingGroups[0].Settings.Select(s => s.Id).Should().Equal(100, 110, 120);
        panel.SettingGroups[1].Settings.Select(s => s.Id).Should().Equal(0);

        // Switching to Z tab updates list and motion profile
        panel.SelectAxisTabCommand.Execute(panel.AxisTabs.Single(t => t.Letter == "Z"));
        panel.SelectedAxisTab.Letter.Should().Be("Z");
        panel.SettingGroups[0].Settings.Select(s => s.Id).Should().Equal(102, 112, 122);
        panel.MotionProfile.AxisLetter.Should().Be("Z");
        panel.MotionProfile.MaxRateMmMin.Should().Be(2000);

        // Live edit on active axis updates the motion profile immediately
        panel.Settings.Single(s => s.Id == 122).Value = "400";
        panel.MotionProfile.Acceleration.Should().Be(400);
        panel.AxisTabs.Single(t => t.Letter == "Z").HasDirty.Should().BeTrue();
        panel.AxisTabs.Single(t => t.Letter == "X").HasDirty.Should().BeFalse();
    }

    [Fact]
    public void MotionProfile_ComputesTrapezoidalAndTriangularProfiles_AndAnimatesDeterministically()
    {
        using var profile = new AxisMotionProfileViewModel();
        // 6000 mm/min = 100 mm/s, accel = 200 mm/s² -> t_a = 0.5 s, d_a = 25 mm
        profile.UpdateFromAxisSettings(0, "X", stepsPerMm: 800, maxRateMmMin: 6000,
            acceleration: 200, maxTravelMm: 300, motorCurrentMa: 1200, microsteps: 16,
            resetDistanceToAxis: true);

        profile.IsValid.Should().BeTrue();
        profile.IsTriangular.Should().BeFalse();
        profile.AccelTime.Should().BeApproximately(0.5, 1e-6);
        profile.CruiseTime.Should().BeApproximately(0.5, 1e-6);
        profile.TotalTime.Should().BeApproximately(1.5, 1e-6);
        profile.PeakVelocityMmS.Should().BeApproximately(100.0, 1e-6);
        profile.PeakStepRateHz.Should().BeApproximately(80000.0, 1e-3);

        // Short move (20 mm < 50 mm) -> triangular
        profile.TestDistanceText = "20";
        profile.IsTriangular.Should().BeTrue();
        profile.CruiseTime.Should().Be(0);
        profile.PeakVelocityMmS.Should().BeLessThan(100.0);

        // Deterministic animation step
        profile.IsLooping = false;
        profile.PlaybackSpeed = 1.0;
        profile.TogglePlayCommand.Execute(null);
        profile.IsPlaying.Should().BeTrue();
        profile.AdvanceBy(profile.AccelTime);
        profile.CurrentVelocityMmS.Should().BeApproximately(profile.PeakVelocityMmS, 1e-3);
        profile.AdvanceBy(profile.TotalTime);
        profile.CurrentTime.Should().BeApproximately(profile.TotalTime, 1e-6);
        profile.IsPlaying.Should().BeFalse();
    }

    [Fact]
    public async Task StepperAxisBitmasks_AreDecomposedPerAxisTab_AndReassembledOnSave()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(0, "5"),   // common scalar -> stays in Stepper & Timing
            Setting(1, "25"),  // common scalar -> stays in Stepper & Timing
            Setting(2, "1"),   // axis bitmask -> X=on, Y=off, Z=off
            Setting(3, "2"),   // axis bitmask -> X=off, Y=on, Z=off
            Setting(100, "800"),
            Setting(101, "800"),
            Setting(102, "400"));

        SettingCategoryNode axes = panel.CategoryTree
            .Single(c => c.Key == "Motion")
            .Children.Single(c => c.Key == "Axes");
        axes.IsSelected = true;

        // X tab: $100 + projected boolean rows for $2 and $3; common group has ONLY $0 and $1
        panel.SettingGroups.Select(g => g.GroupName).Should().Equal("X Axis", "Common — All Axes (Motor Timing)");
        panel.SettingGroups[0].Rows.Select(r => r.Id).Should().Equal(100, 2, 3);
        panel.SettingGroups[1].Rows.Select(r => r.Id).Should().Equal(0, 1);

        ControllerSettingRowViewModel xStepInv = panel.SettingGroups[0].Rows.Single(r => r.Id == 2);
        ControllerSettingRowViewModel xDirInv = panel.SettingGroups[0].Rows.Single(r => r.Id == 3);
        xStepInv.IsBooleanEditor.Should().BeTrue();
        xStepInv.IsAxisBitProjection.Should().BeTrue();
        xStepInv.Name.Should().StartWith("X Axis ");
        xStepInv.BoolValue.Should().BeTrue();
        xDirInv.BoolValue.Should().BeFalse();

        // Switch to Z tab and toggle $3 on -> bit 2 (4) added to existing Y bit (2) => 6
        panel.SelectAxisTabCommand.Execute(panel.AxisTabs.Single(t => t.Letter == "Z"));
        ControllerSettingRowViewModel zDirInv = panel.SettingGroups[0].Rows.Single(r => r.Id == 3);
        zDirInv.Name.Should().StartWith("Z Axis ");
        zDirInv.BoolValue.Should().BeFalse();
        zDirInv.BoolValue = true;

        panel.Settings.Single(s => s.Id == 3).Value.Should().Be("6");
        panel.AxisTabs.Single(t => t.Letter == "Z").HasDirty.Should().BeTrue();
        panel.AxisTabs.Single(t => t.Letter == "X").HasDirty.Should().BeFalse();
        panel.AxisTabs.Single(t => t.Letter == "Y").HasDirty.Should().BeFalse();
        panel.HasUnsavedChanges.Should().BeTrue();

        // Save sends the single assembled bitmask value $3=6
        await panel.SaveAllCommand.ExecuteAsync(null);
        await _controller.Received(1).SaveSettingAsync(3, 6.0, Arg.Any<CancellationToken>());
        panel.HasUnsavedChanges.Should().BeFalse();
        panel.AxisTabs.Should().OnlyContain(t => !t.HasDirty);
    }

    [Fact]
    public async Task ValueKinds_ClassifyIntegerDecimalAndText_AndSaveRejectsNonIntegerValues()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(0, "5.00000"),       // Integer (step pulse time µs)
            Setting(29, "2.00000"),      // Integer (step pulse delay µs)
            Setting(30, "24000.000"),    // Integer (max spindle rpm)
            Setting(33, "5000.000"),     // Integer (PWM Hz)
            Setting(110, "5000.000"),    // Integer (axis max rate mm/min)
            Setting(120, "300.000"),     // Integer (axis accel mm/s²)
            Setting(150, "16.00000"),    // Integer (microsteps)
            Setting(100, "800.12500"),   // Decimal (steps/mm)
            Setting(170, "-0.500"),      // Signed decimal (dual axis offset)
            Setting(300, "grblHAL"),     // Text (hostname)
            Setting(1, "25"));           // Integer (idle delay ms)

        var rows = new Dictionary<int, ControllerSettingRowViewModel>();
        foreach (SettingCategoryNode child in panel.CategoryTree.SelectMany(c => c.Children))
        {
            child.IsSelected = true;
            foreach (ControllerSettingRowViewModel row in panel.SettingGroups.SelectMany(g => g.Rows))
                rows[row.Id] = row;
        }
        panel.CategoryTree.Single(c => c.Key == "Motion").Children.Single(c => c.Key == "Axes").IsSelected = true;
        foreach (ControllerSettingRowViewModel row in panel.SettingGroups.SelectMany(g => g.Rows))
            rows[row.Id] = row;

        rows[0].Value.Should().Be("5");
        rows[29].Value.Should().Be("2");
        rows[110].Value.Should().Be("5000");
        rows[120].Value.Should().Be("300");
        rows[150].Value.Should().Be("16");
        rows[100].Value.Should().Be("800.125");
        rows[170].Value.Should().Be("-0.5");

        rows[0].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[29].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[30].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[33].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[110].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[120].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[150].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[150].IsIntegerInput.Should().BeTrue();
        rows[150].AllowsNegative.Should().BeFalse();
        rows[1].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Integer);
        rows[100].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Decimal);
        rows[170].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Decimal);
        rows[170].AllowsNegative.Should().BeTrue();
        rows[300].ValueKind.Should().Be(GrblPilot.Core.Grbl.GrblSettingValueKind.Text);

        // Save refuses fractional value for an integer setting ($150)
        panel.Settings.Single(s => s.Id == 150).Value = "16.5";
        await panel.SaveAllCommand.ExecuteAsync(null);
        await _controller.DidNotReceive()
            .SaveSettingAsync(150, Arg.Any<double>(), Arg.Any<CancellationToken>());
        panel.StatusMessage.Should().Contain("$150").And.Contain("integer");
    }

    [Fact]
    public async Task HomingPhases_DisableAxesAlreadyClaimedInEarlierPhases_AndClearConflicts()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(44, "4"),  // Phase 1: Z (4)
            Setting(45, "1"),  // Phase 2: X (1)
            Setting(46, "0")); // Phase 3: none

        panel.CategoryTree.Single(c => c.Key == "Motion")
            .Children.Single(c => c.Key == "Homing").IsSelected = true;

        var rows = panel.SettingGroups.SelectMany(g => g.Rows).ToDictionary(r => r.Id);
        var p1 = rows[44].Bitmask!;
        var p2 = rows[45].Bitmask!;
        var p3 = rows[46].Bitmask!;

        // Phase 1 has all axes enabled
        p1.Options.Should().OnlyContain(o => o.IsEnabled);

        // Phase 2 disables Z (4); X (1) and Y (2) remain enabled
        p2.Options.Single(o => o.BitValue == 4).IsEnabled.Should().BeFalse();
        p2.Options.Single(o => o.BitValue == 1).IsEnabled.Should().BeTrue();
        p2.Options.Single(o => o.BitValue == 2).IsEnabled.Should().BeTrue();

        // Phase 3 disables both Z (4) and X (1)
        p3.Options.Single(o => o.BitValue == 4).IsEnabled.Should().BeFalse();
        p3.Options.Single(o => o.BitValue == 1).IsEnabled.Should().BeFalse();
        p3.Options.Single(o => o.BitValue == 2).IsEnabled.Should().BeTrue();

        // Claiming X (1) in Phase 1 automatically clears and disables X in Phase 2
        p1.Options.Single(o => o.BitValue == 1).IsChecked = true;
        rows[45].Value.Should().Be("0");
        p2.Options.Single(o => o.BitValue == 1).IsEnabled.Should().BeFalse();
        p2.Options.Single(o => o.BitValue == 1).IsChecked.Should().BeFalse();
    }

    [Fact]
    public async Task Network_StaticIpFields_AreDisabledWhenDhcpOrAutoIp_AndEnabledWhenStatic()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(300, "grblHAL"),
            Setting(301, "1"), // DHCP
            Setting(302, "192.168.0.17"),
            Setting(303, "192.168.0.1"),
            Setting(304, "255.255.255.0"),
            Setting(305, "23"));

        var rows = panel.SettingGroups.SelectMany(g => g.Rows).ToDictionary(r => r.Id);

        rows[300].IsEnabled.Should().BeTrue();
        rows[301].IsEnabled.Should().BeTrue();
        rows[302].IsEnabled.Should().BeFalse();
        rows[303].IsEnabled.Should().BeFalse();
        rows[304].IsEnabled.Should().BeFalse();
        rows[305].IsEnabled.Should().BeTrue();

        // Switch to Static (0) -> static IP fields become enabled.
        rows[301].Bitmask!.Options.Single(o => o.BitValue == 0).IsChecked = true;
        rows[302].IsEnabled.Should().BeTrue();
        rows[303].IsEnabled.Should().BeTrue();
        rows[304].IsEnabled.Should().BeTrue();

        // Switch to AutoIP (2) -> static IP fields become disabled.
        rows[301].Bitmask!.Options.Single(o => o.BitValue == 2).IsChecked = true;
        rows[302].IsEnabled.Should().BeFalse();
        rows[303].IsEnabled.Should().BeFalse();
        rows[304].IsEnabled.Should().BeFalse();

        // Discard reverts $301 back to DHCP (1) and keeps static fields disabled.
        panel.DiscardChanges();
        rows[301].Value.Should().Be("1");
        rows[302].IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Network_WebSocketPort_IsHiddenFromTreeListAndFilter_ButRetainedInSettings()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(301, "0"),
            Setting(305, "23"),
            Setting(307, "81"));

        // Still kept in underlying table so export/import never silently drops it.
        panel.Settings.Should().Contain(s => s.Id == 307);

        // Hidden from category tree count and visible rows.
        SettingCategoryNode network = panel.CategoryTree
            .Single(c => c.Key == "System")
            .Children.Single(c => c.Key == "Network");
        network.Count.Should().Be(2);
        network.IsSelected = true;

        panel.SettingGroups.SelectMany(g => g.Rows).Select(r => r.Id)
            .Should().BeEquivalentTo([301, 305]);

        // Hidden from search results too.
        panel.Filter = "$307";
        panel.SettingGroups.Should().BeEmpty();
        panel.HasMatches.Should().BeFalse();
    }

    [Fact]
    public async Task Network_TcpPort_UsesTcpNameInCatalog()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(305, "23"));

        panel.Settings[0].Name.Should().Be("TCP port");
        panel.Settings[0].Description.Should().Contain("TCP");
        panel.Settings[0].Description.Should().NotContainEquivalentOf("telnet");
    }

    [Fact]
    public async Task Network_ControllerName_UsesPlainName_AndSavesAsText()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(300, "grblHAL"));

        panel.Settings[0].Name.Should().Be("Controller name");
        panel.Settings[0].Description.Should().NotContainEquivalentOf("hostname");

        panel.Settings[0].Value = "  lathe-01  ";
        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.Received(1).SaveSettingAsync(300, "lathe-01", Arg.Any<CancellationToken>());
        await _controller.DidNotReceive()
            .SaveSettingAsync(300, Arg.Any<double>(), Arg.Any<CancellationToken>());
        panel.Settings[0].IsDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Network_ControllerName_RefusesEmptyValue()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(300, "grblHAL"));

        panel.Settings[0].Value = "   ";
        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.DidNotReceive()
            .SaveSettingAsync(300, Arg.Any<string>(), Arg.Any<CancellationToken>());
        panel.Settings[0].IsDirty.Should().BeTrue();
    }

    [Theory]
    [InlineData("선반1")]
    [InlineData("lathe 01")]
    [InlineData("lathe_01")]
    [InlineData("cnc-한글")]
    public async Task Network_ControllerName_RefusesNonAsciiOrInvalidCharacters(string invalidName)
    {
        SettingsViewModel panel = await LoadedAsync(Setting(300, "grblHAL"));

        panel.Settings[0].Value = invalidName;
        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.DidNotReceive()
            .SaveSettingAsync(300, Arg.Any<string>(), Arg.Any<CancellationToken>());
        panel.Settings[0].IsDirty.Should().BeTrue();
        panel.StatusMessage.Should().Contain("$300");
        panel.StatusMessage.Should().Contain("letters, digits, and hyphens");
    }

    [Fact]
    public async Task Network_ControllerName_RefusesValueLongerThan63Characters()
    {
        SettingsViewModel panel = await LoadedAsync(Setting(300, "grblHAL"));

        panel.Settings[0].Value = new string('a', 64);
        await panel.SaveAllCommand.ExecuteAsync(null);

        await _controller.DidNotReceive()
            .SaveSettingAsync(300, Arg.Any<string>(), Arg.Any<CancellationToken>());
        panel.Settings[0].IsDirty.Should().BeTrue();
        panel.StatusMessage.Should().Contain("$300");
        panel.StatusMessage.Should().Contain("63");
    }

    [Fact]
    public async Task Network_Settings301To305_AreFoldedIntoDetailGroup_AndExpandedOnSearch()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(300, "grblHAL"),
            Setting(301, "1"),
            Setting(302, "192.168.0.17"),
            Setting(303, "192.168.0.1"),
            Setting(304, "255.255.255.0"),
            Setting(305, "23"));

        panel.CategoryTree.Single(c => c.Key == "System")
            .Children.Single(c => c.Key == "Network").IsSelected = true;

        panel.SettingGroups.Should().HaveCount(2);

        ControllerSettingGroup mainGroup = panel.SettingGroups[0];
        mainGroup.IsCollapsible.Should().BeFalse();
        mainGroup.IsExpanded.Should().BeTrue();
        mainGroup.Rows.Select(r => r.Id).Should().Equal(300);

        ControllerSettingGroup detailGroup = panel.SettingGroups[1];
        detailGroup.GroupName.Should().Be("Detail settings");
        detailGroup.IsCollapsible.Should().BeTrue();
        detailGroup.IsExpanded.Should().BeFalse();
        detailGroup.Rows.Select(r => r.Id).Should().Equal(301, 302, 303, 304, 305);

        // Searching expands the Detail group so matches are immediately visible.
        panel.Filter = "$305";
        ControllerSettingGroup searchDetail = panel.SettingGroups.Single();
        searchDetail.IsCollapsible.Should().BeTrue();
        searchDetail.IsExpanded.Should().BeTrue();
        searchDetail.Rows.Select(r => r.Id).Should().Equal(305);
    }

    [Fact]
    public async Task CoreSettings_ParkingPulloutAndOffsetLock_AreCatalogedCorrectly()
    {
        SettingsViewModel panel = await LoadedAsync(
            Setting(56, "5.0"),
            Setting(486, "5")); // G59.1 (1) | G59.3 (4)

        panel.CategoryTree.Single(c => c.Key == "SafetySignals")
            .Children.Single(c => c.Key == "Safety").IsSelected = true;
        ControllerSettingRowViewModel row56 = panel.SettingGroups
            .SelectMany(g => g.Rows).Single(r => r.Id == 56);
        row56.Name.Should().Be("Parking pull-out dist.");
        row56.Unit.Should().Be("mm");
        row56.Description.Should().NotBeNullOrWhiteSpace();

        panel.CategoryTree.Single(c => c.Key == "System")
            .Children.Single(c => c.Key == "General").IsSelected = true;
        ControllerSettingRowViewModel row486 = panel.SettingGroups
            .SelectMany(g => g.Rows).Single(r => r.Id == 486);
        row486.Name.Should().Be("Lock coordinate systems");
        row486.IsBitmaskOrEnumEditor.Should().BeTrue();
        row486.Bitmask!.Options.Single(o => o.BitValue == 1).IsChecked.Should().BeTrue();
        row486.Bitmask!.Options.Single(o => o.BitValue == 2).IsChecked.Should().BeFalse();
        row486.Bitmask!.Options.Single(o => o.BitValue == 4).IsChecked.Should().BeTrue();
    }
}
