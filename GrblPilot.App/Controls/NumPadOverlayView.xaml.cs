using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GrblPilot.App.Controls;

public partial class NumPadOverlayView : UserControl
{
    private string _buffer = string.Empty;

    public event Action<string>? Confirmed;
    public event Action? Cancelled;

    public NumPadOverlayView() => InitializeComponent();

    public void Open(string title, string initialValue)
    {
        TitleText.Text = title;
        _buffer = initialValue ?? string.Empty;
        UpdateDisplay();
        Visibility = Visibility.Visible;
    }

    private void UpdateDisplay() =>
        DisplayText.Text = string.IsNullOrEmpty(_buffer) ? "0" : _buffer;

    private void OnDigitClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string d })
        {
            if (_buffer == "0")
                _buffer = d;
            else
                _buffer += d;
            UpdateDisplay();
        }
    }

    private void OnDotClick(object sender, RoutedEventArgs e)
    {
        if (!_buffer.Contains('.'))
        {
            _buffer = string.IsNullOrEmpty(_buffer) ? "0." : _buffer + ".";
            UpdateDisplay();
        }
    }

    private void OnNegateClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_buffer) || _buffer == "0")
            return;

        _buffer = _buffer.StartsWith('-') ? _buffer[1..] : "-" + _buffer;
        UpdateDisplay();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _buffer = string.Empty;
        UpdateDisplay();
    }

    private void OnBackspaceClick(object sender, RoutedEventArgs e)
    {
        if (_buffer.Length > 0)
        {
            _buffer = _buffer[..^1];
            UpdateDisplay();
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        Visibility = Visibility.Collapsed;
        Confirmed?.Invoke(string.IsNullOrEmpty(_buffer) ? "0" : _buffer);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Visibility = Visibility.Collapsed;
        Cancelled?.Invoke();
    }

    private void OnBackdropMouseDown(object sender, MouseButtonEventArgs e) => OnCloseClick(sender, e);
    private void OnCardMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
