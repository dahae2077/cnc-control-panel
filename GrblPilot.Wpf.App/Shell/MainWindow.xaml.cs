/*
 * MainWindow.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// Shell window. The ViewModel owns every piece of behaviour; this file only loads the XAML
/// (AGENTS.md: code-behind is <c>InitializeComponent()</c> and nothing else).
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
