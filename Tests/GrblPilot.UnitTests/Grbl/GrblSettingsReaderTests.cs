using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Grbl;

/// <summary>
/// The settings half of the protocol, exercised without a link: what <c>$ES</c>/<c>$$</c>/<c>$EG</c>
/// answer becomes the list every consumer reads.
/// </summary>
/// <remarks>
/// The load is the <b>baseline</b>: a setting the controller reported is not a change waiting to be
/// written, so nothing off a fresh dump may be dirty. A reader that filled the value through the
/// public setter left the whole table marked edited — and the settings panel, whose Save writes the
/// dirty rows, would then have written about two hundred settings the operator never touched.
/// </remarks>
public class GrblSettingsReaderTests
{
    private static readonly string[] Details =
    [
        "0|0|Step pulse time|us|5|###0.000|3|100",
        "13|0|Report inches|bool|0||0|1",
        "20|1|Soft limits|bool|0||0|1",
        "110|1|X max rate|mm/min|6|0.000|1|5000",
        "ok",
    ];

    private static readonly string[] Values =
    [
        "$0=10.000",
        "$13=0",
        "$20=1",
        "$110=800.000",
        "ok",
    ];

    private static readonly string[] Groups = ["0|Motor control", "1|Work area", "ok"];

    /// <summary>A reader whose controller always answers with the three dumps above.</summary>
    private static GrblSettingsReader Reader() => new((command, _) => Task.FromResult<IReadOnlyList<string>>(
        command switch
        {
            GrblConstants.CMD_GETSETTINGSDETAILS => Details,
            GrblConstants.CMD_GETSETTINGS => Values,
            GrblConstants.CMD_GETSETTINGSGROUPS => Groups,
            _ => [],
        }));

    [Fact]
    public async Task Load_CarriesTheValuesAndTheGroupNames()
    {
        IReadOnlyList<ControllerSetting> settings = await Reader().LoadAsync(link: new object());

        settings.Should().HaveCount(4);
        settings[0].Id.Should().Be(0);
        settings[0].Value.Should().Be("10.000");
        settings[0].GroupName.Should().Be("Motor control");
        settings[3].Id.Should().Be(110);
        settings[3].Value.Should().Be("800.000");
        settings[3].GroupName.Should().Be("Work area");
        settings[3].Unit.Should().Be("mm/min");
        settings[3].Min.Should().Be(1);
        settings[3].Max.Should().Be(5000);
    }

    [Fact]
    public async Task Load_LeavesNothingMarkedAsChanged()
    {
        IReadOnlyList<ControllerSetting> settings = await Reader().LoadAsync(link: new object());

        settings.Should().OnlyContain(setting => !setting.IsDirty,
            "the values just came off the controller: there is nothing to write back yet");
        settings.Should().OnlyContain(setting => setting.LoadedValue == setting.Value);
    }

    [Fact]
    public async Task Load_ThenAnEdit_IsTheOnlyChange()
    {
        IReadOnlyList<ControllerSetting> settings = await Reader().LoadAsync(link: new object());

        settings[3].Value = "900.000";

        settings.Where(setting => setting.IsDirty).Should().ContainSingle()
            .Which.Id.Should().Be(110);
    }

    [Fact]
    public async Task Load_ParsesBracketedGrblHalEsAndEgLines()
    {
        string[] bracketedDetails =
        [
            "[SETTING:0|1|Step pulse time|us|6|#0.0|2.0|50.0]",
            "[SETTING:4|1|Invert step enable|mask|4|#|0|63]",
            "[SETTING:110|2|X max rate|mm/min|6|0.000|1|5000]",
            "ok",
        ];
        string[] bracketedValues =
        [
            "$0=5.0",
            "$4=63",
            "$110=1200.000",
            "ok",
        ];
        string[] bracketedGroups =
        [
            "[SETTINGGROUP:1|0|Stepper]",
            "[SETTINGGROUP:2|0|Axes]",
            "ok",
        ];

        var reader = new GrblSettingsReader((command, _) => Task.FromResult<IReadOnlyList<string>>(
            command switch
            {
                GrblConstants.CMD_GETSETTINGSDETAILS => bracketedDetails,
                GrblConstants.CMD_GETSETTINGS => bracketedValues,
                GrblConstants.CMD_GETSETTINGSGROUPS => bracketedGroups,
                _ => [],
            }));

        IReadOnlyList<ControllerSetting> settings = await reader.LoadAsync(link: new object());

        settings.Should().HaveCount(3);
        settings[0].Id.Should().Be(0);
        settings[0].Name.Should().Be("Step pulse time");
        settings[0].GroupName.Should().Be("Stepper");
        settings[1].Id.Should().Be(4);
        settings[1].Value.Should().Be("63");
        settings[1].GroupName.Should().Be("Stepper");
        settings[2].Id.Should().Be(110);
        settings[2].GroupName.Should().Be("Axes");
    }

    [Fact]
    public void Catalog_ProvidesMetadataForCommonSettings()
    {
        GrblSettingCatalog.TryGet(0, out GrblSettingMetadata? s0).Should().BeTrue();
        s0!.EnglishName.Should().Be("Step pulse time");
        s0.DefaultUnit.Should().Be("µs");
        s0.EnglishDescription.Should().NotBeNullOrWhiteSpace();

        GrblSettingCatalog.TryGet(4, out GrblSettingMetadata? s4).Should().BeTrue();
        s4!.GroupKey.Should().Be("Stepper");

        GrblSettingCatalog.TryGet(110, out GrblSettingMetadata? s110).Should().BeTrue();
        s110!.EnglishName.Should().Be("X max rate");
    }
}
