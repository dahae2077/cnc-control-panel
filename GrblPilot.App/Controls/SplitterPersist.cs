using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GrblPilot.App.Controls;

/// <summary>
/// Attached behaviors that synchronize a <see cref="GridSplitter"/>'s position with a bound
/// ViewModel property (persisted via app settings).
/// <list type="bullet">
///   <item><see cref="RightColumnWidthProperty"/> — persists the pixel width of the column immediately to the right of the splitter.</item>
///   <item><see cref="SplitRatioProperty"/> — persists the proportional share (0..1) of the column immediately to the left of the splitter.</item>
/// </list>
/// </summary>
public static class SplitterPersist
{
    public static readonly DependencyProperty RightColumnWidthProperty = DependencyProperty.RegisterAttached(
        "RightColumnWidth", typeof(double), typeof(SplitterPersist),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnRightColumnWidthChanged));

    public static readonly DependencyProperty SplitRatioProperty = DependencyProperty.RegisterAttached(
        "SplitRatio", typeof(double), typeof(SplitterPersist),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSplitRatioChanged));

    public static void SetRightColumnWidth(DependencyObject element, double value) =>
        element.SetValue(RightColumnWidthProperty, value);

    public static double GetRightColumnWidth(DependencyObject element) =>
        (double)element.GetValue(RightColumnWidthProperty);

    public static void SetSplitRatio(DependencyObject element, double value) =>
        element.SetValue(SplitRatioProperty, value);

    public static double GetSplitRatio(DependencyObject element) =>
        (double)element.GetValue(SplitRatioProperty);

    private static void OnRightColumnWidthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not GridSplitter splitter)
            return;

        splitter.Loaded -= OnRightSplitterLoaded;
        splitter.DragCompleted -= OnRightSplitterDragCompleted;
        splitter.Loaded += OnRightSplitterLoaded;
        splitter.DragCompleted += OnRightSplitterDragCompleted;

        if (splitter.IsLoaded && e.NewValue is double width && !double.IsNaN(width) && width > 0)
            ApplyRightColumnWidth(splitter, width);
    }

    private static void OnRightSplitterLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not GridSplitter splitter)
            return;

        double width = GetRightColumnWidth(splitter);
        if (!double.IsNaN(width) && width > 0)
            ApplyRightColumnWidth(splitter, width);
    }

    private static void OnRightSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is not GridSplitter splitter || splitter.Parent is not Grid grid)
            return;

        int rightIndex = Grid.GetColumn(splitter) + 1;
        if (rightIndex < 0 || rightIndex >= grid.ColumnDefinitions.Count)
            return;

        double actual = grid.ColumnDefinitions[rightIndex].ActualWidth;
        if (actual > 0)
            SetRightColumnWidth(splitter, Math.Round(actual, 1));
    }

    private static void ApplyRightColumnWidth(GridSplitter splitter, double width)
    {
        if (splitter.Parent is not Grid grid)
            return;

        int rightIndex = Grid.GetColumn(splitter) + 1;
        if (rightIndex < 0 || rightIndex >= grid.ColumnDefinitions.Count)
            return;

        ColumnDefinition col = grid.ColumnDefinitions[rightIndex];
        double clamped = Math.Clamp(width, col.MinWidth > 0 ? col.MinWidth : 100, col.MaxWidth);
        if (Math.Abs(col.Width.Value - clamped) > 0.5 || !col.Width.IsAbsolute)
            col.Width = new GridLength(clamped, GridUnitType.Pixel);
    }

    private static void OnSplitRatioChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not GridSplitter splitter)
            return;

        splitter.Loaded -= OnRatioSplitterLoaded;
        splitter.DragCompleted -= OnRatioSplitterDragCompleted;
        splitter.Loaded += OnRatioSplitterLoaded;
        splitter.DragCompleted += OnRatioSplitterDragCompleted;

        if (splitter.IsLoaded && e.NewValue is double ratio && !double.IsNaN(ratio) && ratio > 0 && ratio < 1)
            ApplySplitRatio(splitter, ratio);
    }

    private static void OnRatioSplitterLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not GridSplitter splitter)
            return;

        double ratio = GetSplitRatio(splitter);
        if (!double.IsNaN(ratio) && ratio > 0 && ratio < 1)
            ApplySplitRatio(splitter, ratio);
    }

    private static void OnRatioSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is not GridSplitter splitter || splitter.Parent is not Grid grid)
            return;

        int leftIndex = Grid.GetColumn(splitter) - 1;
        int rightIndex = Grid.GetColumn(splitter) + 1;
        if (leftIndex < 0 || rightIndex >= grid.ColumnDefinitions.Count)
            return;

        double left = grid.ColumnDefinitions[leftIndex].ActualWidth;
        double right = grid.ColumnDefinitions[rightIndex].ActualWidth;
        double total = left + right;
        if (total <= 0)
            return;

        double ratio = Math.Clamp(left / total, 0.15, 0.85);
        SetSplitRatio(splitter, Math.Round(ratio, 4));
    }

    private static void ApplySplitRatio(GridSplitter splitter, double ratio)
    {
        if (splitter.Parent is not Grid grid)
            return;

        int leftIndex = Grid.GetColumn(splitter) - 1;
        int rightIndex = Grid.GetColumn(splitter) + 1;
        if (leftIndex < 0 || rightIndex >= grid.ColumnDefinitions.Count)
            return;

        double clamped = Math.Clamp(ratio, 0.15, 0.85);
        grid.ColumnDefinitions[leftIndex].Width = new GridLength(clamped, GridUnitType.Star);
        grid.ColumnDefinitions[rightIndex].Width = new GridLength(1.0 - clamped, GridUnitType.Star);
    }
}
