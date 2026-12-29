/*
 * SettingCategoryNode.cs - part of GrblPilot UI library
 *
 * One node in the two-level category navigation tree of the controller settings panel.
 */

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GrblPilot.UI.Features.Settings;

/// <summary>
/// Represents a top-level category or second-level subcategory in the controller settings tree.
/// </summary>
public partial class SettingCategoryNode : ObservableObject
{
    private readonly Action<SettingCategoryNode>? _onSelected;

    public SettingCategoryNode(
        string key,
        bool isTopLevel,
        IReadOnlyCollection<string> includedGroupKeys,
        Action<SettingCategoryNode>? onSelected = null)
    {
        Key = key;
        IsTopLevel = isTopLevel;
        IncludedGroupKeys = new HashSet<string>(includedGroupKeys, StringComparer.OrdinalIgnoreCase);
        _onSelected = onSelected;
        AutomationId = $"settings.tree.{key.ToLowerInvariant()}";
    }

    /// <summary>Stable identifier used to preserve selection across reloads and language switches.</summary>
    public string Key { get; }

    /// <summary>True for root nodes (All and top-level categories); false for child subcategories.</summary>
    public bool IsTopLevel { get; }

    /// <summary>Stable automation identifier for UI tests.</summary>
    public string AutomationId { get; }

    /// <summary>Catalog group keys included when this node is selected. Empty means all settings.</summary>
    public HashSet<string> IncludedGroupKeys { get; }

    /// <summary>Child subcategory nodes for a two-level tree.</summary>
    public ObservableCollection<SettingCategoryNode> Children { get; } = new();

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _parentTitle = string.Empty;

    [ObservableProperty]
    private int _count;

    [ObservableProperty]
    private bool _hasDirty;

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        if (!value)
            return;

        if (IsTopLevel)
        {
            // Top-level category nodes are expand/collapse folders only — they have no page.
            IsSelected = false;
            return;
        }

        _onSelected?.Invoke(this);
    }

    /// <summary>Display label for the right pane header (includes parent category when applicable).</summary>
    public string Breadcrumb =>
        string.IsNullOrEmpty(ParentTitle) ? Title : $"{ParentTitle}  ›  {Title}";
}
