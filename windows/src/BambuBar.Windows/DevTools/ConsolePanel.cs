using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BambuBar.Core.App;
using BambuBar.Theme;

namespace BambuBar.DevTools;

/// <summary>
/// The developer console in the main window: a strip under the title bar, as in erk and yazıt. Output above, the
/// command line below, monospaced, in the theme's colours; errors in red. Enter runs, ↑↓ walk the history, Tab
/// completes, Esc (or the console key on an empty line) closes.
/// </summary>
public sealed class ConsolePanel : Border
{
    private enum Role { Command, Text, Error, Muted }

    public const double OpenHeight = 260;
    private const int MaxLines = 400;
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    private readonly ConsoleCommands _commands;
    private readonly ConsoleHistory _history;
    private readonly Action<IReadOnlyList<string>> _saveHistory;
    private readonly StackPanel _lines = new();
    private readonly ScrollViewer _scroll;
    private readonly TextBox _input;
    private readonly TextBlock _prompt;
    private bool _dark;

    public event Action? CloseRequested;

    public bool IsOpen { get; private set; }
    public TextBox Input => _input;

    public ConsolePanel(ConsoleCommands commands, ConsoleHistory history, Action<IReadOnlyList<string>> saveHistory)
    {
        _commands = commands;
        _history = history;
        _saveHistory = saveHistory;
        VerticalAlignment = VerticalAlignment.Top;
        Height = 0;
        Visibility = Visibility.Collapsed;
        BorderThickness = new Thickness(0, 0, 0, 1);
        ClipToBounds = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        AutomationPropertiesName("console");

        _scroll = new ScrollViewer
        {
            Content = _lines, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(14, 8, 14, 4),
            Focusable = false,
        };
        _prompt = new TextBlock { Text = "›", FontFamily = Mono, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        _input = new TextBox
        {
            FontFamily = Mono, FontSize = 13, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), AcceptsTab = false,
        };
        System.Windows.Automation.AutomationProperties.SetName(_input, "console input");
        _input.PreviewKeyDown += OnInputKey;
        var line = new DockPanel { Margin = new Thickness(14, 4, 14, 8), Height = 26, LastChildFill = true };
        DockPanel.SetDock(_prompt, Dock.Left);
        line.Children.Add(_prompt);
        line.Children.Add(_input);
        var root = new DockPanel();
        DockPanel.SetDock(line, Dock.Bottom);
        root.Children.Add(line);
        root.Children.Add(_scroll);
        Child = root;
        ApplyTheme();
        Print(ConsoleText.T("geliştirici konsolu · help komutları listeler · Esc kapatır",
            "developer console · help lists the commands · Esc closes"), Role.Muted);
    }

    private void AutomationPropertiesName(string name) => System.Windows.Automation.AutomationProperties.SetName(this, name);

    /// <summary>Restyles the strip and every line for the current theme.</summary>
    public void ApplyTheme(bool? dark = null)
    {
        _dark = dark ?? AppTheme.Current == ThemeVariant.Dark;
        var p = TamgaTheme.For(_dark);
        Background = new SolidColorBrush(p.Bg2);
        BorderBrush = new SolidColorBrush(p.Divider);
        _input.Foreground = new SolidColorBrush(p.Text);
        _input.CaretBrush = new SolidColorBrush(p.Text);
        _input.SelectionBrush = new SolidColorBrush(TamgaTheme.Accent);
        _prompt.Foreground = new SolidColorBrush(p.Text3);
        foreach (var block in _lines.Children.OfType<TextBlock>()) Color(block, (Role)block.Tag);
    }

    private void Color(TextBlock block, Role role)
    {
        var p = TamgaTheme.For(_dark);
        block.Foreground = new SolidColorBrush(role switch
        {
            Role.Command => p.Text2,
            Role.Error => _dark ? System.Windows.Media.Color.FromRgb(0xFF, 0x6B, 0x6B) : System.Windows.Media.Color.FromRgb(0xC6, 0x28, 0x28),
            Role.Muted => p.Text3,
            _ => p.Text,
        });
    }

    private void Print(string text, Role role)
    {
        if (text.Length == 0) return;
        var block = new TextBlock
        {
            Text = text, FontFamily = Mono, FontSize = 13, TextWrapping = TextWrapping.Wrap, Tag = role,
            Margin = new Thickness(0, role == Role.Command ? 6 : 1, 0, 1),
        };
        Color(block, role);
        _lines.Children.Add(block);
        while (_lines.Children.Count > MaxLines) _lines.Children.RemoveAt(0);
        _scroll.ScrollToEnd();
    }

    public void Open()
    {
        if (IsOpen) { _input.Focus(); return; }
        IsOpen = true;
        Visibility = Visibility.Visible;
        Animate(OpenHeight, null);
        Dispatcher.BeginInvoke(() => { _input.Focus(); Keyboard.Focus(_input); _scroll.ScrollToEnd(); },
            System.Windows.Threading.DispatcherPriority.Input);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Animate(0, () => { if (!IsOpen) Visibility = Visibility.Collapsed; });
        if (Window.GetWindow(this) is { } window) Keyboard.Focus(window);
    }

    /// <summary>Open at once, for an offscreen picture.</summary>
    public void ShowOpen()
    {
        IsOpen = true;
        Visibility = Visibility.Visible;
        BeginAnimation(HeightProperty, null);
        Height = OpenHeight;
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    /// <summary>A line the app adds on its own (developer mode turned on).</summary>
    public void Note(string text) => Print(text, Role.Muted);

    private void Animate(double to, Action? done)
    {
        if (!AppTheme.AnimationsEnabled)
        {
            BeginAnimation(HeightProperty, null);
            Height = to;
            done?.Invoke();
            return;
        }
        var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done is not null) animation.Completed += (_, _) => done();
        BeginAnimation(HeightProperty, animation);
    }

    private void OnInputKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                Submit();
                break;
            case Key.Up:
                e.Handled = true;
                if (_history.Previous() is { } older) SetLine(older);
                break;
            case Key.Down:
                e.Handled = true;
                SetLine(_history.Next());
                break;
            case Key.Tab:
                e.Handled = true;
                Complete();
                break;
            case Key.Escape:
                e.Handled = true;
                CloseRequested?.Invoke();
                break;
        }
    }

    private void SetLine(string text)
    {
        _input.Text = text;
        _input.CaretIndex = text.Length;
    }

    private void Complete()
    {
        var options = _commands.Complete(_input.Text);
        if (options.Count == 0) return;
        if (options.Count == 1) { SetLine(options[0] + " "); return; }
        var shared = ConsoleCommands.CommonPrefix(options);
        if (shared.Length > _input.Text.Length) SetLine(shared);
        Print(string.Join("  ", options.Select(o => o.Split(' ')[^1])), Role.Muted);
    }

    private void Submit()
    {
        var line = _input.Text.Trim();
        _input.Clear();
        _history.Add(line);
        if (line.Length == 0) return;
        _saveHistory(_history.Lines);
        Execute(line);
    }

    /// <summary>Runs a line as if typed (Snapshot's console pictures use it too).</summary>
    public void Execute(string line)
    {
        Print("› " + line, Role.Command);
        switch (line.ToLowerInvariant())
        {
            case "clear":
                _lines.Children.Clear();
                return;
            case "exit":
                CloseRequested?.Invoke();
                return;
        }
        var result = _commands.RunLine(line);
        Print(result.Text, result.Code == 0 ? Role.Text : Role.Error);
    }
}
