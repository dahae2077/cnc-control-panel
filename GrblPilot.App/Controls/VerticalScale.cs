using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GrblPilot.App.Controls;

/// <summary>
/// Scales a single child element uniformly to match its host <see cref="Grid"/>'s
/// vertical height (<c>ActualHeight / DesignHeight</c>), while dynamically adjusting the
/// child's unscaled <see cref="FrameworkElement.Width"/> so it always fills the host's
/// full horizontal width without blank side margins or vertical shrinking.
/// </summary>
public static class VerticalScale
{
    public static readonly DependencyProperty DesignHeightProperty =
        DependencyProperty.RegisterAttached(
            "DesignHeight", typeof(double), typeof(VerticalScale),
            new PropertyMetadata(0.0, OnDesignHeightChanged));

    public static readonly DependencyProperty PublishDesignHeightProperty =
        DependencyProperty.RegisterAttached(
            "PublishDesignHeight", typeof(double), typeof(VerticalScale),
            new PropertyMetadata(0.0, OnPublishDesignHeightChanged));

    public static readonly DependencyProperty PublishFixedHeightProperty =
        DependencyProperty.RegisterAttached(
            "PublishFixedHeight", typeof(double), typeof(VerticalScale),
            new PropertyMetadata(0.0, OnPublishFixedHeightChanged));

    public static readonly DependencyProperty CurrentScaleProperty =
        DependencyProperty.RegisterAttached(
            "CurrentScale", typeof(double), typeof(VerticalScale),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits, OnCurrentScaleChanged));

    public static readonly DependencyProperty ApplyScaleProperty =
        DependencyProperty.RegisterAttached(
            "ApplyScale", typeof(bool), typeof(VerticalScale),
            new PropertyMetadata(false, OnApplyScaleChanged));

    public static readonly DependencyProperty FitToScaleProperty =
        DependencyProperty.RegisterAttached(
            "FitToScale", typeof(bool), typeof(VerticalScale),
            new PropertyMetadata(false, OnFitToScaleChanged));

    public static double GetDesignHeight(DependencyObject element) =>
        (double)element.GetValue(DesignHeightProperty);

    public static void SetDesignHeight(DependencyObject element, double value) =>
        element.SetValue(DesignHeightProperty, value);

    public static double GetPublishDesignHeight(DependencyObject element) =>
        (double)element.GetValue(PublishDesignHeightProperty);

    public static void SetPublishDesignHeight(DependencyObject element, double value) =>
        element.SetValue(PublishDesignHeightProperty, value);

    public static double GetPublishFixedHeight(DependencyObject element) =>
        (double)element.GetValue(PublishFixedHeightProperty);

    public static void SetPublishFixedHeight(DependencyObject element, double value) =>
        element.SetValue(PublishFixedHeightProperty, value);

    public static double GetCurrentScale(DependencyObject element) =>
        (double)element.GetValue(CurrentScaleProperty);

    public static void SetCurrentScale(DependencyObject element, double value) =>
        element.SetValue(CurrentScaleProperty, value);

    public static bool GetApplyScale(DependencyObject element) =>
        (bool)element.GetValue(ApplyScaleProperty);

    public static void SetApplyScale(DependencyObject element, bool value) =>
        element.SetValue(ApplyScaleProperty, value);

    public static bool GetFitToScale(DependencyObject element) =>
        (bool)element.GetValue(FitToScaleProperty);

    public static void SetFitToScale(DependencyObject element, bool value) =>
        element.SetValue(FitToScaleProperty, value);

    private static void OnPublishDesignHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.Loaded -= OnPublishLayoutChanged;
        element.SizeChanged -= OnPublishLayoutChanged;

        if (e.NewValue is double designHeight && designHeight > 0)
        {
            element.Loaded += OnPublishLayoutChanged;
            element.SizeChanged += OnPublishLayoutChanged;
            if (element.IsLoaded)
                PublishScale(element, designHeight);
        }
    }

    private static void OnPublishFixedHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        double designHeight = GetPublishDesignHeight(element);
        if (designHeight > 0 && element.IsLoaded)
            PublishScale(element, designHeight);
    }

    private static void OnPublishLayoutChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element)
            return;

        double designHeight = GetPublishDesignHeight(element);
        if (designHeight > 0)
            PublishScale(element, designHeight);
    }

    private static void PublishScale(FrameworkElement element, double designHeight)
    {
        if (element.ActualHeight <= 0)
            return;

        double availableHeight = element.ActualHeight - GetPublishFixedHeight(element);
        if (availableHeight <= 0)
            return;

        double scale = availableHeight / designHeight;
        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
            return;

        if (Math.Abs(GetCurrentScale(element) - scale) > 0.0005)
            SetCurrentScale(element, scale);
    }

    private static void OnApplyScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        if (e.NewValue is true)
            ApplyElementScale(element, GetCurrentScale(element));
        else
            element.LayoutTransform = Transform.Identity;
    }

    private static void OnFitToScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Panel panel)
            return;

        panel.Loaded -= OnFitToScaleLayoutChanged;
        panel.SizeChanged -= OnFitToScaleLayoutChanged;

        if (e.NewValue is true)
        {
            panel.Loaded += OnFitToScaleLayoutChanged;
            panel.SizeChanged += OnFitToScaleLayoutChanged;
            if (panel.IsLoaded)
                ApplyFitToScale(panel, GetCurrentScale(panel));
        }
        else if (panel.Children.Count > 0 && panel.Children[0] is FrameworkElement child)
        {
            child.ClearValue(FrameworkElement.WidthProperty);
            child.ClearValue(FrameworkElement.HeightProperty);
            child.LayoutTransform = Transform.Identity;
        }
    }

    private static void OnFitToScaleLayoutChanged(object sender, RoutedEventArgs e)
    {
        if (sender is Panel panel)
            ApplyFitToScale(panel, GetCurrentScale(panel));
    }

    private static void OnCurrentScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not double scale)
            return;

        if (d is FrameworkElement element && GetApplyScale(element))
            ApplyElementScale(element, scale);

        if (d is Panel panel && GetFitToScale(panel))
            ApplyFitToScale(panel, scale);
    }

    private static void ApplyFitToScale(Panel panel, double scale)
    {
        if (panel.Children.Count == 0 || panel.ActualWidth <= 0 || panel.ActualHeight <= 0)
            return;

        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
            return;

        if (panel.Children[0] is not FrameworkElement child)
            return;

        if (Math.Abs(scale - 1.0) <= 0.0005)
        {
            child.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
            child.ClearValue(FrameworkElement.VerticalAlignmentProperty);
            child.ClearValue(FrameworkElement.WidthProperty);
            child.ClearValue(FrameworkElement.HeightProperty);
            child.LayoutTransform = Transform.Identity;
            return;
        }

        double targetWidth = panel.ActualWidth / scale;
        double targetHeight = panel.ActualHeight / scale;

        if (child.HorizontalAlignment != HorizontalAlignment.Left)
            child.HorizontalAlignment = HorizontalAlignment.Left;
        if (child.VerticalAlignment != VerticalAlignment.Top)
            child.VerticalAlignment = VerticalAlignment.Top;

        if (double.IsNaN(child.Width) || Math.Abs(child.Width - targetWidth) > 0.1)
            child.Width = targetWidth;
        if (double.IsNaN(child.Height) || Math.Abs(child.Height - targetHeight) > 0.1)
            child.Height = targetHeight;

        ApplyElementScale(child, scale);
    }

    private static void ApplyElementScale(FrameworkElement element, double scale)
    {
        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
            return;

        if (element.LayoutTransform is ScaleTransform existing)
        {
            if (Math.Abs(existing.ScaleX - scale) > 0.0005 || Math.Abs(existing.ScaleY - scale) > 0.0005)
            {
                existing.ScaleX = scale;
                existing.ScaleY = scale;
            }
        }
        else
        {
            element.LayoutTransform = new ScaleTransform(scale, scale);
        }
    }

    private static void OnDesignHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Panel panel)
            return;

        panel.Loaded -= OnLayoutChanged;
        panel.SizeChanged -= OnLayoutChanged;

        if (e.NewValue is double designHeight && designHeight > 0)
        {
            panel.Loaded += OnLayoutChanged;
            panel.SizeChanged += OnLayoutChanged;
            if (panel.IsLoaded)
                Apply(panel, designHeight);
        }
    }

    private static void OnLayoutChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not Panel panel)
            return;

        double designHeight = GetDesignHeight(panel);
        if (designHeight > 0)
            Apply(panel, designHeight);
    }

    private static void Apply(Panel panel, double designHeight)
    {
        if (panel.Children.Count == 0 || panel.ActualWidth <= 0 || panel.ActualHeight <= 0)
            return;

        if (panel.Children[0] is not FrameworkElement child)
            return;

        double scale = panel.ActualHeight / designHeight;
        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
            return;

        double targetWidth = panel.ActualWidth / scale;

        if (child.HorizontalAlignment != HorizontalAlignment.Left)
            child.HorizontalAlignment = HorizontalAlignment.Left;
        if (child.VerticalAlignment != VerticalAlignment.Top)
            child.VerticalAlignment = VerticalAlignment.Top;

        if (double.IsNaN(child.Height) || Math.Abs(child.Height - designHeight) > 0.1)
            child.Height = designHeight;
        if (double.IsNaN(child.Width) || Math.Abs(child.Width - targetWidth) > 0.1)
            child.Width = targetWidth;

        if (child.LayoutTransform is ScaleTransform existing)
        {
            if (Math.Abs(existing.ScaleX - scale) > 0.0005 || Math.Abs(existing.ScaleY - scale) > 0.0005)
            {
                existing.ScaleX = scale;
                existing.ScaleY = scale;
            }
        }
        else
        {
            child.LayoutTransform = new ScaleTransform(scale, scale);
        }
    }
}
