using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GrblPilot.App.Controls;

/// <summary>
/// Initializes the rightmost column of a 3-column <see cref="Grid"/> to
/// <c>ActualHeight * RightAspectRatio</c> so it opens at the designed vertical-to-horizontal
/// proportion, while allowing the user to drag a <see cref="GridSplitter"/> in column 1 to
/// resize horizontally without snapping back.
/// </summary>
public static class AspectRatioColumn
{
    public static readonly DependencyProperty RightAspectRatioProperty =
        DependencyProperty.RegisterAttached(
            "RightAspectRatio", typeof(double), typeof(AspectRatioColumn),
            new PropertyMetadata(0.0, OnRightAspectRatioChanged));

    private static readonly DependencyProperty HasUserResizedProperty =
        DependencyProperty.RegisterAttached(
            "HasUserResized", typeof(bool), typeof(AspectRatioColumn),
            new PropertyMetadata(false));

    private static readonly DependencyProperty SplitterHookedProperty =
        DependencyProperty.RegisterAttached(
            "SplitterHooked", typeof(bool), typeof(AspectRatioColumn),
            new PropertyMetadata(false));

    public static readonly DependencyProperty MinRightDesignWidthProperty =
        DependencyProperty.RegisterAttached(
            "MinRightDesignWidth", typeof(double), typeof(AspectRatioColumn),
            new PropertyMetadata(0.0));

    public static readonly DependencyProperty RightDesignHeightProperty =
        DependencyProperty.RegisterAttached(
            "RightDesignHeight", typeof(double), typeof(AspectRatioColumn),
            new PropertyMetadata(0.0));

    public static readonly DependencyProperty DefaultToMinRightWidthProperty =
        DependencyProperty.RegisterAttached(
            "DefaultToMinRightWidth", typeof(bool), typeof(AspectRatioColumn),
            new PropertyMetadata(false, OnLayoutPropertyChanged));

    public static readonly DependencyProperty DefaultRightWidthFractionProperty =
        DependencyProperty.RegisterAttached(
            "DefaultRightWidthFraction", typeof(double), typeof(AspectRatioColumn),
            new PropertyMetadata(0.0, OnLayoutPropertyChanged));

    public static double GetRightAspectRatio(DependencyObject element) =>
        (double)element.GetValue(RightAspectRatioProperty);

    public static void SetRightAspectRatio(DependencyObject element, double value) =>
        element.SetValue(RightAspectRatioProperty, value);

    public static double GetMinRightDesignWidth(DependencyObject element) =>
        (double)element.GetValue(MinRightDesignWidthProperty);

    public static void SetMinRightDesignWidth(DependencyObject element, double value) =>
        element.SetValue(MinRightDesignWidthProperty, value);

    public static double GetRightDesignHeight(DependencyObject element) =>
        (double)element.GetValue(RightDesignHeightProperty);

    public static void SetRightDesignHeight(DependencyObject element, double value) =>
        element.SetValue(RightDesignHeightProperty, value);

    public static bool GetDefaultToMinRightWidth(DependencyObject element) =>
        (bool)element.GetValue(DefaultToMinRightWidthProperty);

    public static void SetDefaultToMinRightWidth(DependencyObject element, bool value) =>
        element.SetValue(DefaultToMinRightWidthProperty, value);

    public static double GetDefaultRightWidthFraction(DependencyObject element) =>
        (double)element.GetValue(DefaultRightWidthFractionProperty);

    public static void SetDefaultRightWidthFraction(DependencyObject element, double value) =>
        element.SetValue(DefaultRightWidthFractionProperty, value);

    private static void OnRightAspectRatioChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        OnLayoutPropertyChanged(d, e);

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Grid grid)
            return;

        grid.Loaded -= OnGridLayoutChanged;
        grid.SizeChanged -= OnGridLayoutChanged;

        if (GetRightAspectRatio(grid) > 0 || GetDefaultToMinRightWidth(grid) || GetDefaultRightWidthFraction(grid) > 0)
        {
            grid.Loaded += OnGridLayoutChanged;
            grid.SizeChanged += OnGridLayoutChanged;
            if (grid.IsLoaded)
            {
                HookSplitter(grid);
                Apply(grid);
            }
        }
    }

    private static void OnGridLayoutChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not Grid grid)
            return;

        HookSplitter(grid);

        if (GetRightAspectRatio(grid) > 0 || GetDefaultToMinRightWidth(grid) || GetDefaultRightWidthFraction(grid) > 0)
            Apply(grid);
    }

    private static void HookSplitter(Grid grid)
    {
        if ((bool)grid.GetValue(SplitterHookedProperty))
            return;

        foreach (UIElement child in grid.Children)
        {
            if (child is GridSplitter splitter && Grid.GetColumn(splitter) == 1)
            {
                double persistedWidth = SplitterPersist.GetRightColumnWidth(splitter);
                if (!double.IsNaN(persistedWidth) && persistedWidth > 0)
                    grid.SetValue(HasUserResizedProperty, true);

                splitter.DragStarted += (_, _) => grid.SetValue(HasUserResizedProperty, true);
                splitter.DragCompleted += (_, _) => grid.SetValue(HasUserResizedProperty, true);
                grid.SetValue(SplitterHookedProperty, true);
                break;
            }
        }
    }

    private static void Apply(Grid grid)
    {
        if (grid.ColumnDefinitions.Count < 3 || grid.ActualWidth <= 0 || grid.ActualHeight <= 0)
            return;

        ColumnDefinition leftCol = grid.ColumnDefinitions[0];
        ColumnDefinition gapCol = grid.ColumnDefinitions[1];
        ColumnDefinition rightCol = grid.ColumnDefinitions[2];

        double gapWidth = gapCol.Width.IsAbsolute ? gapCol.Width.Value : gapCol.ActualWidth;
        double minLeftWidth = leftCol.MinWidth > 0 ? leftCol.MinWidth : 0;
        double maxRightWidth = Math.Max(0, grid.ActualWidth - gapWidth - minLeftWidth);

        double minRightDesignWidth = GetMinRightDesignWidth(grid);
        double rightDesignHeight = GetRightDesignHeight(grid);
        double minRightWidth = 0;
        if (minRightDesignWidth > 0 && rightDesignHeight > 0)
        {
            double scale = grid.ActualHeight / rightDesignHeight;
            minRightWidth = Math.Min(minRightDesignWidth * scale, maxRightWidth);
            if (Math.Abs(rightCol.MinWidth - minRightWidth) > 0.5)
                rightCol.MinWidth = minRightWidth;
        }
        else if (rightCol.MinWidth > 0)
        {
            minRightWidth = Math.Min(rightCol.MinWidth, maxRightWidth);
        }

        if ((bool)grid.GetValue(HasUserResizedProperty))
        {
            double current = rightCol.Width.IsAbsolute ? rightCol.Width.Value : rightCol.ActualWidth;
            double clamped = Math.Clamp(current, minRightWidth, maxRightWidth);
            if (clamped > 0 && (!rightCol.Width.IsAbsolute || Math.Abs(current - clamped) > 0.5))
                rightCol.Width = new GridLength(clamped, GridUnitType.Pixel);
            return;
        }

        double targetRightWidth;
        double defaultFraction = GetDefaultRightWidthFraction(grid);
        if (defaultFraction > 0)
        {
            double idealRightWidth = Math.Max(0, grid.ActualWidth - gapWidth) * defaultFraction;
            targetRightWidth = Math.Clamp(idealRightWidth, minRightWidth, maxRightWidth);
        }
        else if (GetDefaultToMinRightWidth(grid))
        {
            targetRightWidth = minRightWidth;
        }
        else
        {
            double idealRightWidth = grid.ActualHeight * GetRightAspectRatio(grid);
            targetRightWidth = Math.Clamp(idealRightWidth, minRightWidth, maxRightWidth);
        }

        if (targetRightWidth <= 0)
            return;

        if (!rightCol.Width.IsAbsolute || Math.Abs(rightCol.Width.Value - targetRightWidth) > 0.5)
            rightCol.Width = new GridLength(targetRightWidth, GridUnitType.Pixel);
    }
}
