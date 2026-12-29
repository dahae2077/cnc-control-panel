namespace GrblPilot.UI.Features.Workspace;

/// <summary>Registry of all widget types known to the docking workspace.</summary>
public interface IWidgetRegistry
{
    /// <summary>All registered widget descriptors.</summary>
    IReadOnlyList<WidgetDescriptor> Descriptors { get; }

    /// <summary>Registers a widget descriptor (replaces any existing descriptor with the same ID).</summary>
    void Register(WidgetDescriptor descriptor);

    /// <summary>Looks up a descriptor by its stable widget ID.</summary>
    WidgetDescriptor? Find(string widgetId);

    /// <summary>Checks whether <paramref name="templateId"/> is registered for <paramref name="widgetId"/>.</summary>
    bool HasTemplate(string widgetId, string templateId);
}

/// <summary>Default in-memory <see cref="IWidgetRegistry"/> implementation.</summary>
public sealed class WidgetRegistry : IWidgetRegistry
{
    private readonly List<WidgetDescriptor> _order = [];
    private readonly Dictionary<string, WidgetDescriptor> _byId = new(StringComparer.Ordinal);

    public WidgetRegistry(IEnumerable<IWidgetContributor>? contributors = null)
    {
        if (contributors is null)
            return;

        foreach (IWidgetContributor contributor in contributors)
            contributor.RegisterWidgets(this);
    }

    /// <inheritdoc />
    public IReadOnlyList<WidgetDescriptor> Descriptors => _order;

    /// <inheritdoc />
    public void Register(WidgetDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.Id);

        if (_byId.TryGetValue(descriptor.Id, out WidgetDescriptor? existing))
        {
            int idx = _order.IndexOf(existing);
            if (idx >= 0)
                _order[idx] = descriptor;
        }
        else
        {
            _order.Add(descriptor);
        }

        _byId[descriptor.Id] = descriptor;
    }

    /// <inheritdoc />
    public WidgetDescriptor? Find(string widgetId) =>
        !string.IsNullOrWhiteSpace(widgetId) && _byId.TryGetValue(widgetId, out WidgetDescriptor? d)
            ? d
            : null;

    /// <inheritdoc />
    public bool HasTemplate(string widgetId, string templateId)
    {
        WidgetDescriptor? descriptor = Find(widgetId);
        return descriptor is not null
               && descriptor.Templates.Any(t => string.Equals(t.TemplateId, templateId, StringComparison.Ordinal));
    }
}
