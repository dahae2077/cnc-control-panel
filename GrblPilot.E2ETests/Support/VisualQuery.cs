using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// Queries the rendered visual tree, so scenarios assert on what the user can actually see
/// instead of only on ViewModel state.
/// </summary>
public static class VisualQuery
{
    /// <summary>First descendant of <paramref name="root"/> matching the predicate.</summary>
    public static Control? Find(this Visual root, Func<Control, bool> predicate) =>
        root.GetVisualDescendants().OfType<Control>().FirstOrDefault(predicate);

    /// <summary>First descendant of the given type.</summary>
    public static T? Find<T>(this Visual root) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault();

    /// <summary>Every descendant of the given type, in tree order.</summary>
    public static IEnumerable<T> FindAll<T>(this Visual root) where T : Control =>
        root.GetVisualDescendants().OfType<T>();

    /// <summary>Texts of every rendered <see cref="TextBlock"/> (what is on screen).</summary>
    public static IReadOnlyList<string> Texts(this Visual root) =>
        root.FindAll<TextBlock>()
            .Select(t => t.Text)
            .OfType<string>()
            .ToList();

    /// <summary>Texts of every <see cref="TextBlock"/> as a single searchable string.</summary>
    public static string TextDump(this Visual root) => string.Join(" | ", root.Texts());
}
