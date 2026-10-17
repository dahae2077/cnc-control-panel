/*
 * LatheJobStore.cs - part of ioSender UI library
 *
 * Keeps the console's job between sessions: the script it was closed with, and reading it back.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.AppConfig;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The job the console keeps between sessions, stored as the operator's own Korean script.
/// </summary>
/// <remarks>
/// <para>
/// The script is the store's format because it is the console's own: what is kept is exactly what the
/// operator could have saved to a file, so a kept job is readable, editable and portable, and nothing
/// new has to be versioned. Reading it back goes through the same reader the Open press does, so a
/// stored job cannot be a shape a file could not be.
/// </para>
/// <para>
/// Nothing here decides <em>when</em> a job is loaded: the console offers the last job and loads it
/// when the operator says so. This is only the keeping.
/// </para>
/// </remarks>
public sealed class LatheJobStore
{
    /// <summary>The configuration section the console's job lives in.</summary>
    private const string Section = "Lathe";

    /// <summary>The key the job's script is kept under.</summary>
    private const string ScriptKey = "LastScript";

    private readonly IAppConfigService? _config;
    private readonly ILatheScript _script;

    /// <summary>Builds the store on the app's own configuration, or on nothing when there is none.</summary>
    /// <param name="config">Where the job is kept; <c>null</c> keeps nothing (a console without a store).</param>
    /// <param name="script">The console's script format, used to write and read the job.</param>
    public LatheJobStore(IAppConfigService? config, ILatheScript script)
    {
        _config = config;
        _script = script ?? throw new ArgumentNullException(nameof(script));
    }

    /// <summary>Whether a job can be kept at all.</summary>
    public bool IsAvailable => _config is not null;

    /// <summary>
    /// The job kept last, or <c>null</c> when there is none or it cannot be read back — a job that
    /// would not load is not half-loaded.
    /// </summary>
    public LatheSequence? Load()
    {
        if (_config is null)
            return null;

        string text = _config.GetString(Section, ScriptKey, string.Empty);

        if (string.IsNullOrWhiteSpace(text))
            return null;

        LatheScriptResult result = _script.Read(text);

        return result.Ok ? result.Sequence : null;
    }

    /// <summary>Keeps a job as it stands, so the next session can be offered it.</summary>
    /// <param name="sequence">The job to keep; an empty one keeps nothing.</param>
    public void Keep(LatheSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (_config is null || sequence.IsEmpty)
            return;

        _config.SetString(Section, ScriptKey, _script.Write(sequence));
        _config.Save();
    }
}
