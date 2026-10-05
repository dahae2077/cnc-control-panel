/*
 * SharedComposition.cs - part of GrblPilot integration tests
 *
 * The shared layers plus the edge services a window would provide, so a ViewModel can be resolved
 * without a UI head: no dialog can appear, the settings live in memory and no log needs a console —
 * which is exactly what a test wants. The head itself (its own services, its window) is covered by
 * GrblPilot.UITests.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Extensions;
using System.Collections.ObjectModel;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Macros;
using Microsoft.Extensions.Logging;

namespace GrblPilot.IntegrationTests;

/// <summary>Composition of the shared layers for tests that must not need a UI framework.</summary>
internal static class SharedComposition
{
    /// <summary>
    /// Core + Infrastructure + UI, with logging wired, settings in memory and the dialog service
    /// stubbed. This is the same set the production heads add their own services to
    /// (docs/wpf-migration-design.md §3).
    /// </summary>
    public static IServiceCollection Create()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddGrblPilotCore();
        services.AddGrblPilotInfrastructure();
        services.AddSingleton<IMessageBoxService, SilentMessageBox>();
        services.AddSingleton<IAppConfigService, MemoryAppConfig>();
        services.AddSingleton<IMacroEditorService, NoMacroEditor>();
        services.AddGrblPilotUI();

        return services;
    }

    /// <summary>A message box that does nothing: a test must never wait for an operator.</summary>
    private sealed class SilentMessageBox : IMessageBoxService
    {
        public void ShowError(string title, string message)
        {
        }

        public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(false);
    }

    /// <summary>No macro editor: the head would provide one, and a test must not open a dialog.</summary>
    private sealed class NoMacroEditor : IMacroEditorService
    {
        public bool IsAvailable => false;

        public bool? ShowEditor(ObservableCollection<GrblPilot.Core.GCode.Macro> macros) => false;
    }

    /// <summary>Settings held in memory, so a test neither reads nor writes the operator's file.</summary>
    private sealed class MemoryAppConfig : IAppConfigService
    {
        private readonly Dictionary<string, string> _values = new();

        public string GetString(string section, string key, string defaultValue = "") =>
            _values.TryGetValue(Key(section, key), out string? value) ? value : defaultValue;

        public int GetInt(string section, string key, int defaultValue = 0) =>
            int.TryParse(GetString(section, key), out int value) ? value : defaultValue;

        public bool GetBool(string section, string key, bool defaultValue = false) =>
            bool.TryParse(GetString(section, key), out bool value) ? value : defaultValue;

        public void SetString(string section, string key, string value) => _values[Key(section, key)] = value;

        public void SetInt(string section, string key, int value) => SetString(section, key, value.ToString());

        public void SetBool(string section, string key, bool value) => SetString(section, key, value.ToString());

        public double GetDouble(string section, string key, double defaultValue = 0) =>
            double.TryParse(GetString(section, key), out double value) ? value : defaultValue;

        public void SetDouble(string section, string key, double value) =>
            SetString(section, key, value.ToString());

        public uint GetUInt(string section, string key, uint defaultValue = 0) =>
            uint.TryParse(GetString(section, key), out uint value) ? value : defaultValue;

        public void SetUInt(string section, string key, uint value) => SetString(section, key, value.ToString());

        public void Save()
        {
        }

        private static string Key(string section, string key) => $"{section}:{key}";
    }
}
