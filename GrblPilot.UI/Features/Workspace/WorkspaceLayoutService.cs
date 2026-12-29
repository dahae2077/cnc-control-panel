using System.Text.Json;

namespace GrblPilot.UI.Features.Workspace;

/// <summary>
/// Framework-agnostic docking layout engine: owns the active layout tree, enforces lock and
/// safety-pin guards, normalizes splits/tab groups, clamps floating windows, and delegates
/// persistence to <see cref="ILayoutStore"/>.
/// </summary>
public sealed class WorkspaceLayoutService : IWorkspaceLayoutService
{
    public const string DefaultPresetId = "builtin.default";

    private readonly IWidgetRegistry _registry;
    private readonly ILayoutStore _store;
    private readonly Dictionary<string, WorkspacePreset> _builtInPresets = new(StringComparer.Ordinal);
    private readonly List<WorkspacePreset> _builtInOrder = [];
    private int _nodeSeq = 1;

    public WorkspaceLayoutService(
        IWidgetRegistry registry,
        ILayoutStore store,
        IEnumerable<WorkspacePreset>? builtInPresets = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _store = store ?? throw new ArgumentNullException(nameof(store));

        if (builtInPresets is not null)
        {
            foreach (WorkspacePreset preset in builtInPresets)
                RegisterBuiltInPreset(preset);
        }

        if (_builtInOrder.Count == 0)
            RegisterBuiltInPreset(CreateEmptyDefaultPreset());

        WorkspaceLayout? loaded = _store.LoadActive();
        Current = loaded is not null
            ? MigrateAndClone(loaded)
            : _builtInOrder[0].Layout.Clone();

        Normalize(Current);
    }

    /// <inheritdoc />
    public WorkspaceLayout Current { get; private set; }

    /// <inheritdoc />
    public event EventHandler? LayoutChanged;

    /// <inheritdoc />
    public IReadOnlyList<WorkspacePreset> GetPresets()
    {
        var list = new List<WorkspacePreset>(_builtInOrder);
        foreach (WorkspacePreset userPreset in _store.ListPresets())
        {
            if (!_builtInPresets.ContainsKey(userPreset.PresetId))
                list.Add(userPreset);
        }
        return list;
    }

    /// <inheritdoc />
    public bool DockWidget(string instanceId, string targetNodeId, DockPosition position)
    {
        if (Current.IsLayoutLocked || !Current.Widgets.ContainsKey(instanceId))
            return false;

        if (!ContainsNode(targetNodeId))
            return false;

        // Avoid docking a node onto itself when it is the sole widget in the target tab group.
        if (FindNode(targetNodeId) is TabGroupNode selfGroup
            && selfGroup.WidgetInstanceIds.Count == 1
            && selfGroup.WidgetInstanceIds[0] == instanceId)
            return false;

        RemoveInstanceFromTree(instanceId);

        bool inserted = position == DockPosition.CenterTab
            ? InsertIntoTabGroup(targetNodeId, instanceId)
            : InsertAsSplit(targetNodeId, instanceId, position);

        if (!inserted)
            return false;

        Current.Widgets[instanceId].IsVisible = true;
        Normalize(Current);
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool MoveTab(string instanceId, string targetGroupId, int index)
    {
        if (Current.IsLayoutLocked || !Current.Widgets.ContainsKey(instanceId))
            return false;

        if (FindNode(targetGroupId) is not TabGroupNode targetGroup)
            return false;

        int existingIndex = targetGroup.WidgetInstanceIds.IndexOf(instanceId);
        if (existingIndex >= 0)
        {
            targetGroup.WidgetInstanceIds.RemoveAt(existingIndex);
            if (existingIndex < index)
                index--;
        }
        else
        {
            RemoveInstanceFromTree(instanceId);
            // Removing from another group may have collapsed nodes; re-acquire the target reference.
            targetGroup = FindNode(targetGroupId) as TabGroupNode ?? targetGroup;
        }

        int clamped = Math.Clamp(index, 0, targetGroup.WidgetInstanceIds.Count);
        targetGroup.WidgetInstanceIds.Insert(clamped, instanceId);
        targetGroup.ActiveWidgetInstanceId = instanceId;
        Current.Widgets[instanceId].IsVisible = true;

        Normalize(Current);
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool FloatWidget(string instanceId, double left, double top, double width, double height)
    {
        if (Current.IsLayoutLocked || !Current.Widgets.TryGetValue(instanceId, out WidgetInstanceState? state))
            return false;

        WidgetDescriptor? descriptor = _registry.Find(state.WidgetId);
        if (descriptor is not null && !descriptor.CanFloat)
            return false;

        RemoveInstanceFromTree(instanceId);

        double minW = descriptor?.MinWidth ?? 180;
        double minH = descriptor?.MinHeight ?? 120;

        var floating = new FloatingWindowLayout
        {
            WindowId = NextNodeId("float"),
            Left = left,
            Top = top,
            Width = Math.Max(width, minW),
            Height = Math.Max(height, minH),
            Root = new TabGroupNode
            {
                NodeId = NextNodeId("tab"),
                WidgetInstanceIds = [instanceId],
                ActiveWidgetInstanceId = instanceId,
            },
        };

        Current.FloatingWindows.Add(floating);
        state.IsVisible = true;

        Normalize(Current);
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool ResizeSplit(string splitNodeId, IReadOnlyList<double> sizes)
    {
        if (Current.IsLayoutLocked || FindNode(splitNodeId) is not SplitNode split)
            return false;

        if (sizes.Count != split.Children.Count || sizes.Count == 0)
            return false;

        var normalized = NormalizeWeights(sizes);
        split.Sizes = normalized;
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool SetActiveTab(string tabGroupNodeId, string instanceId)
    {
        if (FindNode(tabGroupNodeId) is not TabGroupNode group
            || !group.WidgetInstanceIds.Contains(instanceId))
            return false;

        if (string.Equals(group.ActiveWidgetInstanceId, instanceId, StringComparison.Ordinal))
            return true;

        group.ActiveWidgetInstanceId = instanceId;
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool SetWidgetVisibility(string instanceId, bool isVisible)
    {
        if (!Current.Widgets.TryGetValue(instanceId, out WidgetInstanceState? state))
            return false;

        if (!isVisible && Current.IsLayoutLocked)
            return false;

        WidgetDescriptor? descriptor = _registry.Find(state.WidgetId);
        if (!isVisible && descriptor is not null && (descriptor.IsSafetyPinned || !descriptor.CanClose))
            return false;

        if (state.IsVisible == isVisible)
            return true;

        state.IsVisible = isVisible;
        if (!isVisible)
        {
            RemoveInstanceFromTree(instanceId);
        }
        else if (!IsPlacedInAnyTree(instanceId))
        {
            AttachToRoot(instanceId);
        }

        Normalize(Current);
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool SetWidgetTemplate(string instanceId, string templateId)
    {
        if (!Current.Widgets.TryGetValue(instanceId, out WidgetInstanceState? state))
            return false;

        if (_registry.Find(state.WidgetId) is not null && !_registry.HasTemplate(state.WidgetId, templateId))
            return false;

        if (string.Equals(state.TemplateId, templateId, StringComparison.Ordinal))
            return true;

        state.TemplateId = templateId;
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool SetWidgetSetting(string instanceId, string key, JsonElement value)
    {
        if (!Current.Widgets.TryGetValue(instanceId, out WidgetInstanceState? state)
            || string.IsNullOrWhiteSpace(key))
            return false;

        state.Settings[key] = value.Clone();
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public void SetLayoutLocked(bool isLocked)
    {
        if (Current.IsLayoutLocked == isLocked)
            return;

        Current.IsLayoutLocked = isLocked;
        RaiseChanged();
    }

    /// <inheritdoc />
    public bool ApplyPreset(string presetId)
    {
        WorkspacePreset? preset = _builtInPresets.TryGetValue(presetId, out WorkspacePreset? builtIn)
            ? builtIn
            : _store.LoadPreset(presetId);

        if (preset is null)
            return false;

        Current = preset.Layout.Clone();
        Current.ActivePresetId = preset.PresetId;
        Normalize(Current);
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public WorkspacePreset SaveCurrentAsPreset(string displayName, string? presetId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        string id = string.IsNullOrWhiteSpace(presetId)
            ? $"user.{Guid.NewGuid():N}"
            : presetId;

        var preset = new WorkspacePreset
        {
            PresetId = id,
            DisplayName = displayName.Trim(),
            IsBuiltIn = false,
            Layout = Current.Clone(),
        };
        preset.Layout.ActivePresetId = id;

        _store.SavePreset(preset);
        Current.ActivePresetId = id;
        RaiseChanged();
        return preset;
    }

    /// <inheritdoc />
    public bool ImportPreset(WorkspacePreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (string.IsNullOrWhiteSpace(preset.PresetId) || preset.Layout is null)
            return false;

        var copy = new WorkspacePreset
        {
            PresetId = preset.PresetId,
            DisplayName = string.IsNullOrWhiteSpace(preset.DisplayName) ? preset.PresetId : preset.DisplayName.Trim(),
            IsBuiltIn = false,
            Layout = MigrateAndClone(preset.Layout),
        };
        copy.Layout.ActivePresetId = copy.PresetId;
        Normalize(copy.Layout);

        _store.SavePreset(copy);
        Current = copy.Layout.Clone();
        RaiseChanged();
        return true;
    }

    /// <inheritdoc />
    public bool DeletePreset(string presetId)
    {
        if (_builtInPresets.ContainsKey(presetId))
            return false;

        return _store.DeletePreset(presetId);
    }

    /// <inheritdoc />
    public void ResetToDefault()
    {
        Current = _builtInOrder[0].Layout.Clone();
        Current.ActivePresetId = _builtInOrder[0].PresetId;
        Normalize(Current);
        RaiseChanged();
    }

    /// <inheritdoc />
    public void ClampFloatingWindows(IReadOnlyList<WorkspaceMonitorRect> monitors)
    {
        if (monitors.Count == 0 || Current.FloatingWindows.Count == 0)
            return;

        bool changed = false;
        WorkspaceMonitorRect primary = monitors[0];

        foreach (FloatingWindowLayout win in Current.FloatingWindows)
        {
            double w = Math.Max(win.Width, 160);
            double h = Math.Max(win.Height, 120);

            bool visibleOnAny = monitors.Any(m => m.Intersects(win.Left, win.Top, w, h));
            if (visibleOnAny)
                continue;

            win.Width = Math.Min(w, primary.Width);
            win.Height = Math.Min(h, primary.Height);
            win.Left = primary.Left + Math.Max(0, (primary.Width - win.Width) / 2);
            win.Top = primary.Top + Math.Max(0, (primary.Height - win.Height) / 2);
            changed = true;
        }

        if (changed)
            RaiseChanged();
    }

    /// <inheritdoc />
    public void Save() => _store.SaveActive(Current);

    // ── Tree helpers & normalization ─────────────────────────

    public static void Normalize(WorkspaceLayout layout)
    {
        layout.Root = NormalizeNode(layout.Root);

        for (int i = layout.FloatingWindows.Count - 1; i >= 0; i--)
        {
            FloatingWindowLayout win = layout.FloatingWindows[i];
            win.Root = NormalizeNode(win.Root);
            if (win.Root is null)
                layout.FloatingWindows.RemoveAt(i);
        }
    }

    private static LayoutNode? NormalizeNode(LayoutNode? node)
    {
        switch (node)
        {
            case TabGroupNode group:
                if (group.WidgetInstanceIds.Count == 0)
                    return null;

                if (group.ActiveWidgetInstanceId is null
                    || !group.WidgetInstanceIds.Contains(group.ActiveWidgetInstanceId))
                    group.ActiveWidgetInstanceId = group.WidgetInstanceIds[0];

                return group;

            case SplitNode split:
                var keptChildren = new List<LayoutNode>();
                var keptSizes = new List<double>();

                for (int i = 0; i < split.Children.Count; i++)
                {
                    LayoutNode? normalizedChild = NormalizeNode(split.Children[i]);
                    if (normalizedChild is null)
                        continue;

                    keptChildren.Add(normalizedChild);
                    double rawSize = i < split.Sizes.Count && split.Sizes[i] > 0 && double.IsFinite(split.Sizes[i])
                        ? split.Sizes[i]
                        : 1.0;
                    keptSizes.Add(rawSize);
                }

                if (keptChildren.Count == 0)
                    return null;

                if (keptChildren.Count == 1)
                    return keptChildren[0];

                split.Children = keptChildren;
                split.Sizes = NormalizeWeights(keptSizes);
                return split;

            default:
                return null;
        }
    }

    private static List<double> NormalizeWeights(IReadOnlyList<double> raw)
    {
        var positive = raw.Select(v => double.IsFinite(v) && v > 0 ? v : 1.0).ToList();
        double sum = positive.Sum();
        if (sum <= 0)
            return Enumerable.Repeat(1.0 / positive.Count, positive.Count).ToList();

        return positive.Select(v => v / sum).ToList();
    }

    private bool InsertIntoTabGroup(string targetNodeId, string instanceId)
    {
        if (FindNode(targetNodeId) is TabGroupNode group)
        {
            group.WidgetInstanceIds.Add(instanceId);
            group.ActiveWidgetInstanceId = instanceId;
            return true;
        }

        // If docked onto a split node with CenterTab, fall back to its first tab group.
        if (FindNode(targetNodeId) is SplitNode split && FindFirstTabGroup(split) is { } first)
        {
            first.WidgetInstanceIds.Add(instanceId);
            first.ActiveWidgetInstanceId = instanceId;
            return true;
        }

        return false;
    }

    private bool InsertAsSplit(string targetNodeId, string instanceId, DockPosition position)
    {
        DockOrientation orientation = position is DockPosition.Left or DockPosition.Right
            ? DockOrientation.Horizontal
            : DockOrientation.Vertical;
        bool insertBefore = position is DockPosition.Left or DockPosition.Top;

        var newGroup = new TabGroupNode
        {
            NodeId = NextNodeId("tab"),
            WidgetInstanceIds = [instanceId],
            ActiveWidgetInstanceId = instanceId,
        };

        if (Current.Root?.NodeId == targetNodeId)
        {
            Current.Root = BuildSplit(Current.Root, newGroup, orientation, insertBefore);
            return true;
        }

        if (TryReplaceNode(Current.Root, targetNodeId, target => BuildSplit(target, newGroup, orientation, insertBefore)))
            return true;

        foreach (FloatingWindowLayout win in Current.FloatingWindows)
        {
            if (win.Root?.NodeId == targetNodeId)
            {
                win.Root = BuildSplit(win.Root, newGroup, orientation, insertBefore);
                return true;
            }

            if (TryReplaceNode(win.Root, targetNodeId, target => BuildSplit(target, newGroup, orientation, insertBefore)))
                return true;
        }

        return false;
    }

    private SplitNode BuildSplit(LayoutNode existing, LayoutNode added, DockOrientation orientation, bool insertBefore) =>
        new()
        {
            NodeId = NextNodeId("split"),
            Orientation = orientation,
            Children = insertBefore ? [added, existing] : [existing, added],
            Sizes = [0.5, 0.5],
        };

    private bool TryReplaceNode(LayoutNode? current, string targetNodeId, Func<LayoutNode, LayoutNode> replace)
    {
        if (current is not SplitNode split)
            return false;

        for (int i = 0; i < split.Children.Count; i++)
        {
            LayoutNode child = split.Children[i];
            if (child.NodeId == targetNodeId)
            {
                split.Children[i] = replace(child);
                return true;
            }

            if (TryReplaceNode(child, targetNodeId, replace))
                return true;
        }

        return false;
    }

    private void RemoveInstanceFromTree(string instanceId)
    {
        RemoveInstance(Current.Root, instanceId);
        foreach (FloatingWindowLayout win in Current.FloatingWindows)
            RemoveInstance(win.Root, instanceId);
    }

    private static void RemoveInstance(LayoutNode? node, string instanceId)
    {
        switch (node)
        {
            case TabGroupNode group:
                if (group.WidgetInstanceIds.Remove(instanceId)
                    && group.ActiveWidgetInstanceId == instanceId)
                    group.ActiveWidgetInstanceId = group.WidgetInstanceIds.FirstOrDefault();
                break;

            case SplitNode split:
                foreach (LayoutNode child in split.Children)
                    RemoveInstance(child, instanceId);
                break;
        }
    }

    private void AttachToRoot(string instanceId)
    {
        if (Current.Root is null)
        {
            Current.Root = new TabGroupNode
            {
                NodeId = NextNodeId("tab"),
                WidgetInstanceIds = [instanceId],
                ActiveWidgetInstanceId = instanceId,
            };
            return;
        }

        if (FindFirstTabGroup(Current.Root) is { } first)
        {
            first.WidgetInstanceIds.Add(instanceId);
            first.ActiveWidgetInstanceId = instanceId;
        }
    }

    private bool IsPlacedInAnyTree(string instanceId) =>
        ContainsInstance(Current.Root, instanceId)
        || Current.FloatingWindows.Any(w => ContainsInstance(w.Root, instanceId));

    private static bool ContainsInstance(LayoutNode? node, string instanceId) => node switch
    {
        TabGroupNode group => group.WidgetInstanceIds.Contains(instanceId),
        SplitNode split => split.Children.Any(c => ContainsInstance(c, instanceId)),
        _ => false,
    };

    private bool ContainsNode(string nodeId) => FindNode(nodeId) is not null;

    private LayoutNode? FindNode(string nodeId)
    {
        LayoutNode? found = FindNode(Current.Root, nodeId);
        if (found is not null)
            return found;

        foreach (FloatingWindowLayout win in Current.FloatingWindows)
        {
            found = FindNode(win.Root, nodeId);
            if (found is not null)
                return found;
        }

        return null;
    }

    private static LayoutNode? FindNode(LayoutNode? node, string nodeId)
    {
        if (node is null)
            return null;

        if (node.NodeId == nodeId)
            return node;

        if (node is SplitNode split)
        {
            foreach (LayoutNode child in split.Children)
            {
                LayoutNode? found = FindNode(child, nodeId);
                if (found is not null)
                    return found;
            }
        }

        return null;
    }

    private static TabGroupNode? FindFirstTabGroup(LayoutNode? node) => node switch
    {
        TabGroupNode group => group,
        SplitNode split => split.Children.Select(FindFirstTabGroup).FirstOrDefault(g => g is not null),
        _ => null,
    };

    private static WorkspaceLayout MigrateAndClone(WorkspaceLayout loaded)
    {
        WorkspaceLayout clone = loaded.Clone();
        clone.SchemaVersion = WorkspaceLayout.CurrentSchemaVersion;
        return clone;
    }

    private void RegisterBuiltInPreset(WorkspacePreset preset)
    {
        var copy = new WorkspacePreset
        {
            PresetId = preset.PresetId,
            DisplayName = preset.DisplayName,
            IsBuiltIn = true,
            Layout = preset.Layout.Clone(),
        };
        _builtInPresets[copy.PresetId] = copy;
        _builtInOrder.Add(copy);
    }

    private static WorkspacePreset CreateEmptyDefaultPreset() => new()
    {
        PresetId = DefaultPresetId,
        DisplayName = "Default",
        IsBuiltIn = true,
        Layout = new WorkspaceLayout
        {
            SchemaVersion = WorkspaceLayout.CurrentSchemaVersion,
            ActivePresetId = DefaultPresetId,
        },
    };

    private string NextNodeId(string prefix) => $"{prefix}-{_nodeSeq++}";

    private void RaiseChanged() => LayoutChanged?.Invoke(this, EventArgs.Empty);
}
