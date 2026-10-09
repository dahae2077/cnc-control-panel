using System.Text.Json;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Infrastructure.Macros;

namespace GrblPilot.UnitTests.Infrastructure;

/// <summary>
/// The operator's macro file: what <c>Save</c> writes is what <c>Load</c> reads back, a fresh
/// installation has no file (and no failure), and a file that cannot be read is kept rather than
/// overwritten — the treatments the app's own configuration file gets.
/// </summary>
public sealed class JsonMacroStoreTests : IDisposable
{
    /// <summary>A directory of this test's own, so nothing here touches the operator's file.</summary>
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "grblpilot-macros-" + Guid.NewGuid().ToString("N"));

    private string MacroFile => Path.Combine(_directory, "macros.json");

    private JsonMacroStore Create(string? filePath = null, IDiagnosticsService? diagnostics = null) =>
        new(diagnostics ?? Substitute.For<IDiagnosticsService>(), filePath ?? MacroFile);

    [Fact]
    public void WhatWasSaved_ComesBack_InOrder()
    {
        Create().Save([
            new Macro { Id = 1, Name = "홈으로", Code = "G28", ConfirmOnExecute = true },
            new Macro { Id = 2, Name = "스핀들 정지", Code = "M5", ConfirmOnExecute = false },
        ]);

        IReadOnlyList<Macro> loaded = Create().Load();

        loaded.Should().HaveCount(2);
        loaded[0].Name.Should().Be("홈으로");
        loaded[0].Code.Should().Be("G28");
        loaded[0].ConfirmOnExecute.Should().BeTrue();
        loaded[1].Name.Should().Be("스핀들 정지");
        loaded[1].ConfirmOnExecute.Should().BeFalse();
    }

    /// <summary>
    /// A macro body is several lines of GCode, and the file is the operator's to read: it has to
    /// survive the round trip whole, and a Korean name has to still read as one in the file.
    /// </summary>
    [Fact]
    public void AMultiLineBody_SurvivesTheRoundTrip_AndStaysReadable()
    {
        const string code = "G21\nG90\nG0 X0 Y0";

        Create().Save([new Macro { Name = "준비", Code = code }]);

        File.ReadAllText(MacroFile).Should().Contain("준비",
            "a macro name is text a person reads in the file, not a run of escapes");

        Create().Load()[0].Code.Should().Be(code);
    }

    [Fact]
    public void NoFileYet_IsAnEmptySet_AndNotAFailure()
    {
        Create().Load().Should().BeEmpty();
        File.Exists(MacroFile).Should().BeFalse("a load must not bring the file into existence");
    }

    [Fact]
    public void AFileThatCannotBeRead_IsKeptAside_Logged_AndTheSetIsEmpty()
    {
        var diagnostics = Substitute.For<IDiagnosticsService>();
        Directory.CreateDirectory(_directory);
        File.WriteAllText(MacroFile, "{ this is not json");

        Create(diagnostics: diagnostics).Load().Should().BeEmpty();

        File.Exists(MacroFile + ".invalid").Should().BeTrue(
            "what the operator wrote is kept where it can be looked at, not overwritten");
        diagnostics.Received().LogWarning(Arg.Is<string>(message => message.Contains("macros.json")));
    }

    [Fact]
    public void SessionOnlyMacros_AreNotPersisted()
    {
        Create().Save([
            new Macro { Name = "이번 세션만", Code = "M5", IsSession = true },
            new Macro { Name = "남는 것", Code = "G28" },
        ]);

        IReadOnlyList<Macro> loaded = Create().Load();

        loaded.Should().ContainSingle().Which.Name.Should().Be("남는 것");
    }

    [Fact]
    public void Save_MakesTheDirectoryItNeeds()
    {
        string nested = Path.Combine(_directory, "nested", "macros.json");

        Create(nested).Save([new Macro { Name = "홈", Code = "G28" }]);

        File.Exists(nested).Should().BeTrue();
    }

    /// <summary>
    /// A save that cannot be written has to reach the caller: the editor is the one that can tell the
    /// operator, and a macro that silently did not save is a macro typed again next session.
    /// </summary>
    [Fact]
    public void Save_ThatCannotWrite_Throws()
    {
        // A file where the directory needs to be: nothing can be written through it.
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "blocker"), string.Empty);
        string blocked = Path.Combine(_directory, "blocker", "macros.json");

        var act = () => Create(blocked).Save([new Macro { Name = "홈", Code = "G28" }]);

        act.Should().Throw<Exception>();
    }

    /// <summary>An empty set is a legitimate save: the operator deleted every macro.</summary>
    [Fact]
    public void SavingAnEmptySet_LeavesAnEmptySet()
    {
        Create().Save([new Macro { Name = "홈", Code = "G28" }]);
        Create().Save([]);

        Create().Load().Should().BeEmpty();
        JsonSerializer.Deserialize<List<Macro>>(File.ReadAllText(MacroFile)).Should().BeEmpty();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test result.
        }
    }
}
