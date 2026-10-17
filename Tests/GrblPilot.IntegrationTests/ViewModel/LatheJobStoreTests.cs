/*
 * LatheJobStoreTests.cs - part of ioSender test library
 *
 * The job the console keeps between sessions: written as the operator's script, read back whole.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Lathe;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// What is kept is exactly what the operator could have saved to a file, so a kept job is read back by
/// the same reader a file goes through. A job that would not read back is not half-loaded, and a
/// console with nowhere to keep a job simply keeps nothing.
/// </summary>
public class LatheJobStoreTests
{
    private readonly FakeConfig _config = new();

    private LatheJobStore Store => new(_config, new LatheScript());

    /// <summary>A kept job comes back with its steps and the settings they were cut with.</summary>
    [Fact]
    public void AKeptJob_LoadsBackWhole()
    {
        LatheSequence job = new()
        {
            Settings = new LatheParameters { StockDiameter = 42, StockLength = 75, FeedRate = 320 },
            Steps = [LatheStep.Facing(1), LatheStep.Turning(42, 30, 40), LatheStep.ToolChange(2)],
        };

        Store.Keep(job);

        LatheSequence? loaded = Store.Load();

        loaded.Should().NotBeNull();
        loaded!.Steps.Should().Equal(job.Steps);
        loaded.Settings.StockDiameter.Should().Be(42);
        loaded.Settings.StockLength.Should().Be(75);
        loaded.Settings.FeedRate.Should().Be(320);
    }

    /// <summary>Keeping twice keeps the latest job — the store is not a history.</summary>
    [Fact]
    public void KeepingAgain_ReplacesTheJob()
    {
        Store.Keep(new LatheSequence { Steps = [LatheStep.Facing(1)] });
        Store.Keep(new LatheSequence { Steps = [LatheStep.Dwell(2)] });

        Store.Load()!.Steps.Should().ContainSingle().Which.Type.Should().Be(LatheStepType.Dwell);
    }

    /// <summary>A console that was never used has nothing to offer.</summary>
    [Fact]
    public void NothingKept_LoadsNothing()
    {
        Store.Load().Should().BeNull();
    }

    /// <summary>An empty job keeps nothing, so the next session is not offered a blank program.</summary>
    [Fact]
    public void AnEmptyJob_KeepsNothing()
    {
        Store.Keep(LatheSequence.Empty);

        Store.Load().Should().BeNull();
    }

    /// <summary>A job that cannot be read back is not half-loaded: the console gets nothing instead.</summary>
    [Fact]
    public void AnUnreadableJob_LoadsNothing()
    {
        _config.SetString("Lathe", "LastScript", "드릴 5");

        Store.Load().Should().BeNull();
    }

    /// <summary>A console with nowhere to keep a job keeps nothing, and says so rather than failing.</summary>
    [Fact]
    public void AConsoleWithoutAStore_KeepsAndLoadsNothing()
    {
        var store = new LatheJobStore(null, new LatheScript());

        store.IsAvailable.Should().BeFalse();
        store.Keep(new LatheSequence { Steps = [LatheStep.Facing(1)] });
        store.Load().Should().BeNull();
    }

    /// <summary>A console with a store says it can keep one — what the console checks before offering.</summary>
    [Fact]
    public void AConsoleWithAStore_CanKeep()
    {
        Store.IsAvailable.Should().BeTrue();
    }

    /// <summary>The app's own configuration, in memory: what a real one stores is one string.</summary>
    private sealed class FakeConfig : IAppConfigService
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public int Saves { get; private set; }

        public string GetString(string section, string key, string defaultValue = "") =>
            _values.TryGetValue($"{section}/{key}", out string? value) ? value : defaultValue;

        public void SetString(string section, string key, string value) =>
            _values[$"{section}/{key}"] = value;

        public void Save() => Saves++;

        public int GetInt(string section, string key, int defaultValue = 0) => defaultValue;

        public void SetInt(string section, string key, int value) { }

        public bool GetBool(string section, string key, bool defaultValue = false) => defaultValue;

        public void SetBool(string section, string key, bool value) { }

        public double GetDouble(string section, string key, double defaultValue = 0d) => defaultValue;

        public void SetDouble(string section, string key, double value) { }

        public uint GetUInt(string section, string key, uint defaultValue = 0u) => defaultValue;

        public void SetUInt(string section, string key, uint value) { }
    }
}
