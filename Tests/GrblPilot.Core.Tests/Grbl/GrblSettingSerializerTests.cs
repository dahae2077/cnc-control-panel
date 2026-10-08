using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Tests.Grbl;

/// <summary>
/// Tests for the settings model and its export/import format: what is used to back up and restore
/// controller settings. The <c>$ES</c> line parsing and the <c>$N=V</c> text format are Grbl's own,
/// so they are exercised through the Grbl classes; the model they fill is protocol-neutral.
/// </summary>
public class GrblSettingSerializerTests
{
    private static ControllerSetting Setting(int id, string value, string name = "") =>
        new(id, value) { Name = name, EnglishName = name };

    [Fact]
    public void ToString_ProducesDollarIdEqualsValue()
    {
        Setting(100, "800.000").ToString().Should().Be("$100=800.000");
    }

    [Fact]
    public void Export_WritesSettingsWithNameComments()
    {
        var text = GrblSettingSerializer.Export(
            new[] { Setting(100, "800.000", "X steps/mm"), Setting(110, "1000.000") });

        text.Should().Contain("$100=800.000");
        text.Should().Contain("$110=1000.000");
        text.Should().Contain("; 100 - X steps/mm");
        text.Should().NotContain("; 110 - ");
    }

    [Fact]
    public void Import_ReadsSettingsAndAppliesNameComment()
    {
        string text = string.Join("\n",
            ";",
            "; 100 - X steps/mm",
            "$100=800.000",
            "$110=1000.000");

        var settings = GrblSettingSerializer.Import(text);

        settings.Should().HaveCount(2);
        settings[0].Id.Should().Be(100);
        settings[0].Value.Should().Be("800.000");
        settings[0].Name.Should().Be("X steps/mm");
        settings[1].Id.Should().Be(110);
        settings[1].Value.Should().Be("1000.000");
        settings[1].Name.Should().BeEmpty();
    }

    [Fact]
    public void ExportThenImport_RoundTripsIdsValuesAndNames()
    {
        var original = new[]
        {
            Setting(0, "10.000", "Step pulse"),
            Setting(100, "800.000", "X steps/mm"),
            Setting(130, "300.000"),
        };

        var restored = GrblSettingSerializer.Import(GrblSettingSerializer.Export(original));

        restored.Should().HaveCount(original.Length);
        for (int i = 0; i < original.Length; i++)
        {
            restored[i].Id.Should().Be(original[i].Id);
            restored[i].Value.Should().Be(original[i].Value);
            restored[i].Name.Should().Be(original[i].Name);
        }
    }

    [Fact]
    public void Import_HandlesWindowsLineEndings()
    {
        var settings = GrblSettingSerializer.Import("; 100 - X\r\n$100=800.000\r\n");

        settings.Should().HaveCount(1);
        settings[0].Value.Should().Be("800.000");
        settings[0].Name.Should().Be("X");
    }

    [Fact]
    public void Import_SkipsMarkersAndNonSettingLines()
    {
        string text = string.Join("\n",
            "%",
            "; some comment",
            "$I=grblHAL 20230401",
            "$N0=G17 G21",
            "$100=800.000",
            "%");

        var settings = GrblSettingSerializer.Import(text);

        settings.Should().HaveCount(1);
        settings[0].Id.Should().Be(100);
        settings[0].Name.Should().BeEmpty();
    }

    [Fact]
    public void Import_EmptyOrWhitespace_ReturnsEmpty()
    {
        GrblSettingSerializer.Import(string.Empty).Should().BeEmpty();
        GrblSettingSerializer.Import("   \n  ").Should().BeEmpty();
    }

    [Fact]
    public void Export_WithGrblHALFirmware_WrapsInPercentMarkers()
    {
        var info = new GrblFirmwareInfo { IsGrblHAL = true, Firmware = "grblHAL" };

        string text = GrblSettingSerializer.Export(new[] { Setting(100, "800.000") }, info);
        string[] lines = text.Split(Environment.NewLine);

        lines[0].Should().Be("%");
        lines[^1].Should().Be("%");
        text.Should().Contain("; [OPT:");
    }

    [Fact]
    public void Export_WithGrblFirmware_DoesNotAddPercentMarkers()
    {
        var info = new GrblFirmwareInfo { IsGrblHAL = false, Firmware = "Grbl" };

        string text = GrblSettingSerializer.Export(new[] { Setting(100, "800.000") }, info);

        text.Split(Environment.NewLine)[0].Should().NotBe("%");
    }

    [Fact]
    public void ParseEsLine_MalformedLine_DoesNotThrow()
    {
        // $ES description lines come from the controller.
        Action act = () => _ = GrblSettingParser.ParseEsLine("x|y|Name");

        act.Should().NotThrow();
    }

    [Fact]
    public void Value_Setter_MarksSettingDirty()
    {
        var setting = Setting(100, "800.000");
        setting.IsDirty.Should().BeFalse();

        setting.Value = "900.000";

        setting.IsDirty.Should().BeTrue();
        setting.ToString().Should().Be("$100=900.000");
    }

    [Fact]
    public void Value_Setter_WithSameValue_IsNotDirty()
    {
        var setting = Setting(100, "800.000");

        setting.Value = "800.000";

        setting.IsDirty.Should().BeFalse();
    }
}
