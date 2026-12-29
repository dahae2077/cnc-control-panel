/*
 * GrblSettingsReader.cs - part of ioSender Core library
 *
 * Reads a Grbl controller's settings ($ES metadata, $$ values, $EG group names) and hands back
 * protocol-neutral ControllerSetting objects. Asked once per link and shared between callers.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// The settings half of the Grbl protocol: what <c>$ES</c>/<c>$$</c>/<c>$EG</c> answer, turned into
/// <see cref="ControllerSetting"/> list. Kept apart from <see cref="GrblProtocol"/> so the command
/// surface stays small; it only needs a way to send one command and collect its lines.
/// </summary>
/// <remarks>
/// The answer is the same for a whole link, so it is cached: two consumers asking at once (the
/// settings panel and the machine model) wait for the same exchange rather than putting about 190
/// lines on the wire twice. A new link or a settings write drops the cache.
/// </remarks>
public sealed class GrblSettingsReader
{
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<string>>> _collect;
    private readonly object _gate = new();

    private object? _link;
    private Task<IReadOnlyList<ControllerSetting>>? _load;

    /// <param name="collect">Sends one command and collects its answer lines until the bus is idle.</param>
    public GrblSettingsReader(Func<string, CancellationToken, Task<IReadOnlyList<string>>> collect) =>
        _collect = collect ?? throw new ArgumentNullException(nameof(collect));

    /// <summary>Read the settings, asking the controller at most once per <paramref name="link"/>.</summary>
    public Task<IReadOnlyList<ControllerSetting>> LoadAsync(object link, CancellationToken ct = default)
    {
        lock (_gate)
        {
            // A different link is a different controller: its settings are its own.
            if (!ReferenceEquals(_link, link))
            {
                _link = link;
                _load = null;
            }

            return _load ??= LoadCoreAsync(ct);
        }
    }

    /// <summary>Drop the cached answer — a new link, or a settings write.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _load = null;
            _link = null;
        }
    }

    private async Task<IReadOnlyList<ControllerSetting>> LoadCoreAsync(CancellationToken ct)
    {
        try
        {
            return await ReadAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // A failed load (timeout, a link that went away) must not stay cached: every consumer
            // after it would be handed the failure without asking again.
            Invalidate();
            throw;
        }
    }

    private async Task<IReadOnlyList<ControllerSetting>> ReadAsync(CancellationToken ct)
    {
        // 1. Setting metadata ($ES)
        var settings = new Dictionary<int, ControllerSetting>();
        foreach (string line in await _collect(GrblConstants.CMD_GETSETTINGSDETAILS, ct).ConfigureAwait(false))
        {
            string trimmed = line.Trim();
            if (trimmed == "ok" || trimmed.Length == 0)
                continue;

            ControllerSetting detail = GrblSettingParser.ParseEsLine(trimmed);
            if (detail.Id >= 0)
                settings[detail.Id] = detail;
        }

        // 2. Setting values ($$)
        foreach (string line in await _collect(GrblConstants.CMD_GETSETTINGS, ct).ConfigureAwait(false))
        {
            string trimmed = line.Trim();
            if (trimmed.Length > 2 && trimmed[0] == '$')
            {
                string[] parts = trimmed.Substring(1).Split('=');
                if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                {
                    if (settings.TryGetValue(id, out var detail))
                        detail.Value = parts[1];
                    else
                        settings[id] = new ControllerSetting(id, parts[1]);
                }
            }
        }

        // 3. Group names ($EG) — accepts both "id|name" and "[SETTINGGROUP:id|parentId|name]"
        var groupNames = new Dictionary<int, string>();
        foreach (string line in await _collect(GrblConstants.CMD_GETSETTINGSGROUPS, ct).ConfigureAwait(false))
        {
            string trimmed = line.Trim();
            if (trimmed == "ok" || trimmed.Length == 0)
                continue;

            bool bracketed = trimmed.StartsWith("[SETTINGGROUP:", StringComparison.OrdinalIgnoreCase) &&
                             trimmed.EndsWith(']');
            string body = bracketed
                ? trimmed.Substring("[SETTINGGROUP:".Length, trimmed.Length - "[SETTINGGROUP:".Length - 1)
                : trimmed;

            string[] parts = body.Split('|');
            if (parts.Length < 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gid))
                continue;

            // Bracketed grblHAL format is "id|parentId|name"; plain format is "id|name".
            string groupName = bracketed && parts.Length >= 3 ? parts[2] : parts[1];
            if (!string.IsNullOrWhiteSpace(groupName))
                groupNames[gid] = groupName;
        }

        // 4. Assign group names, then take what the controller said as the baseline
        var loaded = settings.Values.OrderBy(d => d.Id).ToList();

        foreach (ControllerSetting detail in loaded)
        {
            if (groupNames.TryGetValue(detail.GroupId, out var gname))
                detail.GroupName = gname;

            // Filling a setting assigns its value through the same property an operator types into,
            // so the whole dump would otherwise read as edited. What the controller just reported is
            // the value a later edit is measured against — nothing here is waiting to be written.
            detail.AcceptChanges();
        }

        return loaded.AsReadOnly();
    }
}
