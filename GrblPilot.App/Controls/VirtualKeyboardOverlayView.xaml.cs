using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.Core.Input;

namespace GrblPilot.App.Controls;

public enum KeyboardMode
{
    GCode,
    English,
    Korean,
}

public partial class VirtualKeyboardOverlayView : UserControl
{
    private readonly HangulComposer _composer = new();
    private KeyboardMode _mode = KeyboardMode.GCode;
    private bool _shift;

    public event Action<string>? Submitted;
    public event Action? Cancelled;

    private record KeyDef(string En, string Ko, string EnShift, string KoShift, double Units = 1.0, bool Disabled = false);

    private static readonly KeyDef[][] AlphaRows =
    [
        [
            new("`","`","~","~"), new("1","1","!","!"), new("2","2","@","@"), new("3","3","#","#"),
            new("4","4","$","$"), new("5","5","%","%"), new("6","6","^","^"), new("7","7","&","&"),
            new("8","8","*","*"), new("9","9","(","("), new("0","0",")",")"), new("-","-","_","_"),
            new("=","=","+","+"), new("⌫","⌫","⌫","⌫", 2.0)
        ],
        [
            new("Tab","Tab","Tab","Tab", 1.5, Disabled: true),
            new("Q","ㅂ","Q","ㅃ"), new("W","ㅈ","W","ㅉ"), new("E","ㄷ","E","ㄸ"), new("R","ㄱ","R","ㄲ"),
            new("T","ㅅ","T","ㅆ"), new("Y","ㅛ","Y","ㅛ"), new("U","ㅕ","U","ㅕ"), new("I","ㅑ","I","ㅑ"),
            new("O","ㅐ","O","ㅒ"), new("P","ㅔ","P","ㅖ"), new("[","[","{","{"), new("]","]","}","}"),
            new("\\","\\","|","|", 1.5)
        ],
        [
            new("Caps","Caps","Caps","Caps", 1.75, Disabled: true),
            new("A","ㅁ","A","ㅁ"), new("S","ㄴ","S","ㄴ"), new("D","ㅇ","D","ㅇ"), new("F","ㄹ","F","ㄹ"),
            new("G","ㅎ","G","ㅎ"), new("H","ㅗ","H","ㅗ"), new("J","ㅓ","J","ㅓ"), new("K","ㅏ","K","ㅏ"),
            new("L","ㅣ","L","ㅣ"), new(";",";",":",":"), new("'","'","\"","\""),
            new("확인","확인","확인","확인", 2.25)
        ],
        [
            new("Shift","Shift","Shift","Shift", 2.25),
            new("Z","ㅋ","Z","ㅋ"), new("X","ㅌ","X","ㅌ"), new("C","ㅊ","C","ㅊ"), new("V","ㅍ","V","ㅍ"),
            new("B","ㅠ","B","ㅠ"), new("N","ㅜ","N","ㅜ"), new("M","ㅡ","M","ㅡ"), new(",",",","<","<"),
            new(".",".",">",">"), new("/","/","?","?"),
            new("Shift","Shift","Shift","Shift", 2.75)
        ],
        [
            new("Ctrl","Ctrl","Ctrl","Ctrl", 1.25, Disabled: true),
            new("Win","Win","Win","Win", 1.25, Disabled: true),
            new("Alt","Alt","Alt","Alt", 1.25, Disabled: true),
            new("Space","Space","Space","Space", 6.25),
            new("한/영","한/영","한/영","한/영", 1.25),
            new("Alt","Alt","Alt","Alt", 1.25, Disabled: true),
            new("Menu","Menu","Menu","Menu", 1.25, Disabled: true),
            new("Ctrl","Ctrl","Ctrl","Ctrl", 1.25, Disabled: true)
        ]
    ];

    public VirtualKeyboardOverlayView()
    {
        InitializeComponent();
        SetMode(KeyboardMode.GCode);
    }

    public void Open(string initialText = "", KeyboardMode mode = KeyboardMode.GCode)
    {
        _composer.Reset(initialText);
        _shift = false;
        SetMode(mode);
        UpdateOutput();
        Visibility = Visibility.Visible;
    }

    private void SetMode(KeyboardMode mode)
    {
        _mode = mode;
        bool isGCode = mode == KeyboardMode.GCode;
        GCodePanel.Visibility = isGCode ? Visibility.Visible : Visibility.Collapsed;
        AlphaPanel.Visibility = isGCode ? Visibility.Collapsed : Visibility.Visible;
        SyntaxOutputText.Visibility = isGCode ? Visibility.Visible : Visibility.Collapsed;
        PlainOutputText.Visibility = isGCode ? Visibility.Collapsed : Visibility.Visible;

        HighlightModeTab(TabGCode, mode == KeyboardMode.GCode);
        HighlightModeTab(TabEn, mode == KeyboardMode.English);
        HighlightModeTab(TabKo, mode == KeyboardMode.Korean);

        if (!isGCode)
            BuildAlphaKeyboard();

        UpdateOutput();
    }

    private void HighlightModeTab(Button btn, bool active)
    {
        if (active)
        {
            btn.SetResourceReference(BackgroundProperty, "AuroraTabSelectedBgBrush");
            btn.SetResourceReference(ForegroundProperty, "AppTextPrimaryBrush");
        }
        else
        {
            btn.Background = Brushes.Transparent;
            btn.SetResourceReference(ForegroundProperty, "AppTextMutedBrush");
        }
    }

    private void BuildAlphaKeyboard()
    {
        AlphaPanel.Children.Clear();
        const double unitPx = 48.0;
        const double gap = 6.0;

        foreach (var row in AlphaRows)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, gap) };
            foreach (var key in row)
            {
                double width = key.Units * unitPx + Math.Max(0, key.Units - 1) * gap;
                bool isSpecial = key.En is "Shift" or "⌫" or "확인" or "한/영" or "Space";
                string primary = _mode == KeyboardMode.Korean
                    ? (_shift ? key.KoShift : key.Ko)
                    : (_shift ? key.EnShift : key.En);
                string secondary = _mode == KeyboardMode.Korean ? key.En : key.Ko;

                var btn = new Button
                {
                    Width = width,
                    Height = unitPx,
                    Margin = new Thickness(0, 0, gap, 0),
                    IsEnabled = !key.Disabled,
                    Style = (Style)FindResource("KbKeyBase"),
                };

                if (key.En == "확인")
                {
                    btn.SetResourceReference(BackgroundProperty, "AuroraButtonGradient");
                    btn.Foreground = Brushes.White;
                    btn.BorderThickness = new Thickness(0);
                    btn.Content = "확인";
                }
                else if (key.En == "한/영")
                {
                    btn.SetResourceReference(BackgroundProperty, "AuroraTabSelectedBgBrush");
                    btn.Content = "한/영";
                    btn.FontSize = 14;
                }
                else if (key.En == "Shift" && _shift)
                {
                    btn.SetResourceReference(BackgroundProperty, "AuroraTabSelectedBgBrush");
                    btn.Content = "Shift";
                    btn.FontSize = 14;
                }
                else if (key.En == "Space")
                {
                    btn.Content = "";
                }
                else if (isSpecial || key.Disabled)
                {
                    btn.Content = primary;
                    btn.FontSize = 13.5;
                }
                else
                {
                    // Dual legend: primary large + secondary muted bottom-right
                    var grid = new Grid { Width = width - 8, Height = unitPx - 6 };
                    grid.Children.Add(new TextBlock
                    {
                        Text = primary,
                        FontSize = 18,
                        FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    });
                    if (secondary != primary)
                    {
                        grid.Children.Add(new TextBlock
                        {
                            Text = secondary,
                            FontSize = 11,
                            Opacity = 0.45,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Bottom,
                        });
                    }
                    btn.Content = grid;
                }

                var captured = key;
                btn.Click += (_, _) => OnAlphaKeyPressed(captured);
                panel.Children.Add(btn);
            }
            AlphaPanel.Children.Add(panel);
        }
    }

    private void OnAlphaKeyPressed(KeyDef key)
    {
        if (key.Disabled) return;

        switch (key.En)
        {
            case "⌫":
                _composer.Backspace();
                break;
            case "Space":
                _composer.InputLiteral(' ');
                break;
            case "Shift":
                _shift = !_shift;
                BuildAlphaKeyboard();
                return;
            case "한/영":
                SetMode(_mode == KeyboardMode.Korean ? KeyboardMode.English : KeyboardMode.Korean);
                return;
            case "확인":
                SubmitAndClose();
                return;
            default:
                if (_mode == KeyboardMode.Korean)
                {
                    string j = _shift ? key.KoShift : key.Ko;
                    foreach (char c in j)
                        _composer.InputJamo(c);
                }
                else
                {
                    string e = _shift ? key.EnShift : key.En;
                    foreach (char c in e)
                        _composer.InputLiteral(c);
                }
                if (_shift)
                {
                    _shift = false;
                    BuildAlphaKeyboard();
                }
                break;
        }

        UpdateOutput();
    }

    private void UpdateOutput()
    {
        string text = _composer.GetDisplayText();
        PlainOutputText.Text = text;
        MdiInput.SetSyntaxText(SyntaxOutputText, text);
    }

    private void OnGCodeTokenClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string token })
        {
            string current = _composer.GetDisplayText();
            if (current.Length > 0 && !current.EndsWith(' ') && !(current.Length == 1 && current is "G" or "M"))
                _composer.InputLiteral(' ');
            foreach (char c in token)
                _composer.InputLiteral(c);
            UpdateOutput();
        }
    }

    private void OnLiteralKeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string s })
        {
            string ch = s == "−" ? "-" : s;
            foreach (char c in ch)
                _composer.InputLiteral(c);
            UpdateOutput();
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _composer.Reset();
        UpdateOutput();
    }

    private void OnBackspaceClick(object sender, RoutedEventArgs e)
    {
        _composer.Backspace();
        UpdateOutput();
    }

    private void OnSubmitClick(object sender, RoutedEventArgs e) => SubmitAndClose();

    private void SubmitAndClose()
    {
        _composer.Flush();
        string result = _composer.GetDisplayText();
        Visibility = Visibility.Collapsed;
        Submitted?.Invoke(result);
    }

    private void OnSelectGCodeMode(object sender, RoutedEventArgs e) => SetMode(KeyboardMode.GCode);
    private void OnSelectEnMode(object sender, RoutedEventArgs e) => SetMode(KeyboardMode.English);
    private void OnSelectKoMode(object sender, RoutedEventArgs e) => SetMode(KeyboardMode.Korean);

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Visibility = Visibility.Collapsed;
        Cancelled?.Invoke();
    }

    private void OnBackdropMouseDown(object sender, MouseButtonEventArgs e) => OnCloseClick(sender, e);
    private void OnCardMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
