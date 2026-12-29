/*
 * AppConfigCategoryNode.cs - part of GrblPilot UI library
 *
 * One node in the two-level category navigation tree of the application settings panel.
 */

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>
/// Represents a top-level category or second-level page in the application settings tree.
/// </summary>
public partial class AppConfigCategoryNode : ObservableObject
{
    private readonly Action<AppConfigCategoryNode>? _onSelected;

    public AppConfigCategoryNode(
        string key,
        bool isTopLevel,
        Action<AppConfigCategoryNode>? onSelected = null)
    {
        Key = key;
        IsTopLevel = isTopLevel;
        _onSelected = onSelected;
        AutomationId = $"appconfig.tree.{key.ToLowerInvariant()}";
    }

    /// <summary>Stable identifier used to preserve selection across language switches.</summary>
    public string Key { get; }

    /// <summary>True for root group headers; false for selectable leaf pages.</summary>
    public bool IsTopLevel { get; }

    /// <summary>Stable automation identifier for UI tests.</summary>
    public string AutomationId { get; }

    /// <summary>Child page nodes for a two-level tree.</summary>
    public ObservableCollection<AppConfigCategoryNode> Children { get; } = new();

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _parentTitle = string.Empty;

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
