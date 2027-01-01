using System.Windows;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Controls;

/// <summary>
/// Persists a <see cref="Window"/>'s size and maximized state via <see cref="MainViewModel"/>
/// in Release builds. In Debug builds persistence is skipped so the window always opens at
/// its FHD design default.
/// </summary>
public static class WindowPersist
{
    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(WindowPersist),
            new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject element) =>
        (bool)element.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject element, bool value) =>
        element.SetValue(EnabledProperty, value);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
            return;

        window.SourceInitialized -= OnSourceInitialized;
        window.Closing -= OnClosing;

#if !DEBUG
        if (e.NewValue is true)
        {
            window.SourceInitialized += OnSourceInitialized;
            window.Closing += OnClosing;
        }
#endif
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
#if !DEBUG
        if (sender is not Window window || window.DataContext is not MainViewModel vm)
            return;

        if (!double.IsNaN(vm.WindowWidth) && vm.WindowWidth >= window.MinWidth)
            window.Width = vm.WindowWidth;
        if (!double.IsNaN(vm.WindowHeight) && vm.WindowHeight >= window.MinHeight)
            window.Height = vm.WindowHeight;

        if (WindowFitting.GetFitToWorkArea(window))
            WindowFitting.Apply(window);

        if (vm.WindowIsMaximized)
            window.WindowState = WindowState.Maximized;
#endif
    }

    private static void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
#if !DEBUG
        if (sender is not Window window || window.DataContext is not MainViewModel vm)
            return;

        bool maximized = window.WindowState == WindowState.Maximized;
        Rect bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.Width, window.Height)
            : window.RestoreBounds;

        vm.SaveWindowPlacement(bounds.Width, bounds.Height, maximized);
#endif
    }
}
