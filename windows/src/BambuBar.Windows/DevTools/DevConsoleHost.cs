using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using BambuBar.AppWindow;
using BambuBar.Core.App;

namespace BambuBar.DevTools;

/// <summary>
/// Watches the key under Esc for the main window (scan code 41, whatever the layout). It looks at WM_KEYDOWN before
/// WPF does: a press it uses is swallowed there, so no WM_CHAR follows and nothing types a '"'. Another window in front
/// (a dialog, the panel, a camera) leaves every key alone.
/// </summary>
public static class DevConsoleHost
{
    private const int WmKeyDown = 0x0100;

    private static ConsoleCommands? _commands;
    private static AppSettings? _settings;
    private static ConsoleHistory? _history;
    private static MainWindow? _window;
    private static ConsolePanel? _panel;
    private static bool _installed;

    public static ConsoleCommands? Commands => _commands;

    /// <summary>The app's commands and settings; called once, before the first window.</summary>
    public static void Configure(ConsoleCommands commands, AppSettings settings)
    {
        _commands = commands;
        _settings = settings;
        _history = new ConsoleHistory(settings.Get<string[]>(ConsoleSettings.History));
        if (_installed) return;
        _installed = true;
        ComponentDispatcher.ThreadPreprocessMessage += OnMessage;
    }

    public static bool DevMode
    {
        get => _settings?.Get(ConsoleSettings.DevMode, false) ?? false;
        private set => _settings?.Set(ConsoleSettings.DevMode, value);
    }

    /// <summary>Gives a newly built main window its console strip.</summary>
    public static void Attach(MainWindow window)
    {
        if (_commands is null || _history is null || _settings is null) return;
        var settings = _settings;
        var panel = new ConsolePanel(_commands, _history, lines => settings.Set(ConsoleSettings.History, lines.ToArray()));
        panel.CloseRequested += panel.Close;
        window.AttachConsole(panel);
        _window = window;
        _panel = panel;
        window.Closed += (_, _) =>
        {
            if (_window != window) return;
            _window = null;
            _panel = null;
        };
    }

    /// <summary>Shift+the key: developer mode on (and the console open) or off (and closed).</summary>
    public static void ToggleDevMode()
    {
        var on = !DevMode;
        DevMode = on;
        if (_panel is null) return;
        if (on)
        {
            _panel.Note(ConsoleText.T("geliştirici modu açık · \" konsolu açar / kapatır · Shift+\" modu kapatır",
                "developer mode on · the key under Esc opens / closes · Shift+it turns the mode off"));
            _panel.Open();
        }
        else _panel.Close();
    }

    private static void OnMessage(ref MSG msg, ref bool handled)
    {
        if (handled || msg.message != WmKeyDown || _window is not { } window || _panel is not { } panel) return;
        var vk = (int)msg.wParam;
        var lParam = (long)msg.lParam;
        var scan = ConsoleKeys.ScanCodeOf(lParam);
        if (scan != ConsoleKeys.ScanCode && vk != ConsoleKeys.VirtualKey && vk != ConsoleKeys.Escape) return;
        var focused = Keyboard.FocusedElement;
        var modifiers = Keyboard.Modifiers;
        var action = ConsoleKeys.Decide(scan, vk,
            shift: modifiers.HasFlag(ModifierKeys.Shift),
            ctrlOrAlt: (modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0,
            devMode: DevMode,
            consoleOpen: panel.IsOpen,
            inConsoleLine: ReferenceEquals(focused, panel.Input),
            consoleLineEmpty: panel.Input.Text.Length == 0,
            inTextField: focused is TextBoxBase or PasswordBox,
            dialogOpen: !window.IsActive || !window.IsVisible);
        if (action == ConsoleKeyAction.None) return;
        handled = true;
        if (ConsoleKeys.IsRepeat(lParam)) return;
        switch (action)
        {
            case ConsoleKeyAction.ToggleDevMode: ToggleDevMode(); break;
            case ConsoleKeyAction.ToggleConsole: panel.Toggle(); break;
            case ConsoleKeyAction.CloseConsole: panel.Close(); break;
        }
    }
}
