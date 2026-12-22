using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using BambuBar.Core;
using BambuBar.Core.App;
using BambuBar.Core.Model;
using BambuBar.Core.Protocol;
using BambuBar.Theme;
using BambuBar.TrayPanel;

namespace BambuBar.AppWindow;

/// <summary>
/// The main window's content (the Mac's MainView): a title strip, the sidebar (printer picker with several printers,
/// the pages, the printer's footer with one) and the page on a layer over the backdrop, washed in the colour of the
/// printer's state. Lives in <see cref="MainWindow"/>, or alone for <c>--snapshot</c>. Follows the store while live
/// and redraws at most once per dispatcher turn.
/// </summary>
public sealed class WindowView : Border, IDisposable
{
    /// <summary>The strip at the top that is the window's caption (drag, double-click, Windows' own buttons): 40 until
    /// the window measures Windows' caption buttons and matches their height (MainWindow.FitCaption), so the buttons,
    /// the app's name and the supporter link share one line.</summary>
    public static double DefaultTitleHeight => TamgaTheme.Active ? 48 : 40;
    private double _titleHeight = DefaultTitleHeight;
    private RowDefinition? _titleRow;

    public double TitleHeight
    {
        get => _titleHeight;
        set
        {
            _titleHeight = value;
            if (_titleRow is not null) _titleRow.Height = new GridLength(value);
        }
    }

    private readonly PrinterStore _store;
    private readonly AppSettings _settings;
    private readonly WindowServices _services;
    private readonly bool _animate;
    private readonly HashSet<PrinterSession> _watched = [];
    private readonly Dictionary<AppPage, NavItem> _nav = [];
    private WindowContext _ctx = null!;
    private Border _pageHost = null!;
    private ScrollViewer _scroller = null!;
    private Region _picker = null!;
    private Region _footer = null!;
    private Region _supporter = null!;
    private int _themeStamp;
    private AccessibleGroup _layer = null!;
    private FrameworkElement _appName = null!;
    private bool _showsAppName = true;
    private Page? _page;
    private FrameworkElement? _pageRoot;
    private string _route = "";
    /// <summary>Pages kept after they were left, by route, so going back shows them at once instead of building them
    /// again (measured 100–150 ms a switch). Only pages with nothing running of their own; at most <see cref="KeptPages"/>.</summary>
    private readonly List<(string Route, Page Page, FrameworkElement Root)> _kept = [];
    private const int KeptPages = 8;
    private bool _pending;
    private bool _live = true;
    private bool _transparent;
    private double _captionReserve;

    public WindowView(PrinterStore store, AppSettings settings, WindowServices services, ThemeVariant variant, bool animate)
    {
        _store = store;
        _settings = settings;
        _services = services;
        _animate = animate;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        // Display: glyphs snapped to the pixel grid, as Windows' own apps draw small text (Ideal blurs 11–13 px text).
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Variant = variant;
        Build();
        store.PropertyChanged += OnChanged;
        ((INotifyCollectionChanged)store.Sessions).CollectionChanged += OnSessionsChanged;
        if (services.Updates is { } updates) updates.PropertyChanged += OnChanged;
        Watch();
    }

    public ThemeVariant Variant { get; private set; }
    public ResourceDictionary Theme { get; private set; } = null!;

    /// <summary>The page the sidebar has selected.</summary>
    public AppPage Section { get; private set; } = AppPage.Printer;

    /// <summary>The Printer page shows setup for another printer (the Mac's Navigation.addingPrinter).</summary>
    public bool AddingPrinter { get; private set; }

    /// <summary>A printer found on the network, picked in the panel to set up.</summary>
    public DiscoveredPrinter? SetupCandidate { get; private set; }

    /// <summary>Ctrl+W.</summary>
    public event Action? CloseRequested;

    /// <summary>Follows the store; off while the window is hidden.</summary>
    public bool IsLive
    {
        get => _live;
        set
        {
            _live = value;
            if (value) Refresh();
        }
    }

    /// <summary>Over Mica the window paints no background of its own.</summary>
    public bool TransparentBackground
    {
        get => _transparent;
        set { _transparent = value; PaintBackground(); }
    }

    /// <summary>The app's mark and name in the title strip; off where Windows draws its own title bar (Windows 10).</summary>
    public bool ShowsAppName
    {
        get => _showsAppName;
        set { _showsAppName = value; _appName.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
    }

    private bool _showsCaption;
    private StackPanel _caption = null!;

    /// <summary>bediz: the title strip draws minimize, maximize and close itself, as kamug's title bar does.</summary>
    public bool ShowsCaptionButtons
    {
        get => _showsCaption;
        set { _showsCaption = value; _caption.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
    }

    private CaptionButton _minimize = null!;
    private CaptionButton _maximize = null!;
    private bool _maximized;

    /// <summary>The window is maximized: the middle caption button restores it.</summary>
    public bool Maximized
    {
        get => _maximized;
        set
        {
            _maximized = value;
            _maximize.Set(value ? "\uE923" : "\uE922", value ? Loc.T("Restore Down") : Loc.T("Maximize"));
        }
    }

    /// <summary>bediz: the title bar's own buttons, handled by the window.</summary>
    public event Action? MinimizeRequested;
    public event Action? MaximizeRequested;
    public event Action<bool>? PinChanged;

    /// <summary>bediz: a flat caption button as Windows draws it; the close one turns white on red under the pointer.</summary>
    private sealed class CaptionButton : Button
    {
        private readonly TextBlock _glyph;
        private readonly bool _closes;

        public CaptionButton(string glyph, string name, bool closes = false)
        {
            _closes = closes;
            _glyph = Icons.Glyph(glyph, 10, ThemeKeys.TextPrimary);
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            Content = _glyph;
            Width = 46;
            Background = Brushes.Transparent;
            FocusVisualStyle = Chrome.FocusVisual(new CornerRadius(0));
            Set(glyph, name);
            MouseEnter += (_, _) => Paint();
            MouseLeave += (_, _) => Paint();
            DependencyPropertyDescriptor.FromProperty(IsPressedProperty, typeof(Button)).AddValueChanged(this, (_, _) => Paint());
        }

        public void Set(string glyph, string name)
        {
            _glyph.Text = glyph;
            AutomationProperties.SetName(this, name);
            Ui.Tip(this, name);
        }

        private void Paint()
        {
            var hot = IsMouseOver;
            if (!hot) Background = Brushes.Transparent;
            else if (_closes) Background = Palette.Brush(IsPressed ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xE8, 0x11, 0x23));
            else SetResourceReference(BackgroundProperty, IsPressed ? ThemeKeys.SubtlePressed : ThemeKeys.SubtleHover);
            if (hot && _closes) _glyph.Foreground = Brushes.White;
            else _glyph.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.TextPrimary);
        }
    }

    /// <summary>Room kept free at the right of the title strip for Windows' caption buttons.</summary>
    public double CaptionReserve
    {
        get => _captionReserve;
        set { _captionReserve = value; if (_supporter.Host.Parent is FrameworkElement f) f.Margin = new Thickness(0, 0, value + 12, 0); }
    }

    public void Show(AppPage page)
    {
        Section = page;
        AddingPrinter = false;
        SetupCandidate = null;
        Refresh();
    }

    /// <summary>Opens setup for another printer, prefilled with one found on the network when given.</summary>
    public void AddPrinter(DiscoveredPrinter? candidate)
    {
        Section = AppPage.Printer;
        AddingPrinter = true;
        SetupCandidate = candidate;
        Refresh();
    }

    public void ApplyTheme(ThemeVariant variant)
    {
        if (variant == Variant && _themeStamp == TamgaTheme.Stamp) return;
        Variant = variant;
        _page?.Dispose();
        _page = null;
        // Kept pages were built with the old theme.
        foreach (var (_, page, _) in _kept) page.Dispose();
        _kept.Clear();
        _route = "";
        Build();
        Refresh();
    }

    // MARK: Building

    private void Build()
    {
        _themeStamp = TamgaTheme.Stamp;
        Theme = WindowTheme.Create(Variant);
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(Theme);
        SetResourceReference(TextElement.FontFamilyProperty, ThemeKeys.FontText);
        SetResourceReference(TextElement.ForegroundProperty, ThemeKeys.TextPrimary);
        PaintBackground();
        var dark = ThemeResources.IsDark(Variant);
        var panel = new PanelContext
        {
            Store = _store, Settings = _settings, Theme = Theme, Dark = dark, Animate = _animate,
            Navigate = (destination, printer) => Go(destination, printer),
            Quit = () => { }, ShowsAll = () => false, SetShowsAll = _ => { },
        };
        _ctx = new WindowContext
        {
            Store = _store, Settings = _settings, Services = _services, Theme = Theme, Dark = dark, Animate = _animate,
            Show = Show, AddPrinter = AddPrinter, Panel = panel,
        };

        var root = new Grid();
        root.RowDefinitions.Add(_titleRow = new RowDefinition { Height = new GridLength(TitleHeight) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SidebarWidth()) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var title = TitleStrip();
        Grid.SetColumnSpan(title, 2);
        root.Children.Add(Ui.At(title, 0, 0));
        var sidebar = Sidebar();
        root.Children.Add(Ui.At(Layer(), 1, 1));
        _statusBar = null;
        if (TamgaTheme.Active)
        {
            // bediz: kamug's window: the sidebar on a card of its own, one flat background, a line of facts below.
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = new Border { Child = sidebar, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(10, 6, 0, 4) };
            card.SetResourceReference(BackgroundProperty, WindowKeys.SideFill);
            card.SetResourceReference(BorderBrushProperty, ThemeKeys.CardStroke);
            root.Children.Insert(1, Ui.At(card, 0, 1));
            _sidebarCard = card;
            _sidebarColumn = root.ColumnDefinitions[0];
            ShowSidebar(!_settings.Get(WindowSettings.SidebarHidden, false));
            var status = StatusBar();
            Grid.SetColumnSpan(status, 2);
            root.Children.Add(Ui.At(status, 0, 2));
        }
        else root.Children.Insert(1, Ui.At(sidebar, 0, 1));
        Child = root;
    }

    private Border _sidebarCard = null!;
    private ColumnDefinition _sidebarColumn = null!;
    private ChromeButton? _panelButton;
    private TextBlock? _statusBar;
    private TextBlock? _windowTitle;

    private void ShowSidebar(bool shown)
    {
        _sidebarCard.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        _sidebarColumn.Width = shown ? new GridLength(SidebarWidth() + 11) : new GridLength(0);
        if (_panelButton is { } button) Mark(button, shown);
    }

    /// <summary>A title bar button that stays filled while it's on (kamug's IconBtn:checked).</summary>
    private static void Mark(ChromeButton button, bool on)
    {
        button.Selected = on;
        button.Look = on ? new ButtonLook(WindowKeys.NavSelected, WindowKeys.NavSelected, WindowKeys.NavPressed) : ButtonLook.Subtle;
    }

    /// <summary>kamug's status bar: where the printer is in the list, its name, state, time left.</summary>
    private FrameworkElement StatusBar()
    {
        var icon = Icons.Glyph(AppPage.About.Glyph(), 14, ThemeKeys.TextSecondary);
        _statusBar = Ui.Tabular(Ui.Text("", 12, null, ThemeKeys.TextSecondary));
        _statusBar.Margin = new Thickness(14, 0, 0, 1);
        _statusBar.VerticalAlignment = VerticalAlignment.Center;
        var row = Ui.Columns("Auto", "*");
        row.Children.Add(Ui.At(icon, 0));
        row.Children.Add(Ui.At(_statusBar, 1));
        row.Height = 36;
        row.Margin = new Thickness(20, 0, 20, 0);
        return row;
    }

    private void FillStatus()
    {
        if (_windowTitle is { } title)
            title.Text = _store.Current is { IsOnline: true, Status: { JobName.Length: > 0 } s } && s.State != JobState.Idle ? s.JobName : "";
        if (_statusBar is null) return;
        var parts = new List<string>();
        if (_store.Current is { } current && _store.IsConfigured)
        {
            if (_store.HasMultiplePrinters) parts.Add($"{_store.Sessions.IndexOf(current) + 1} / {_store.Sessions.Count}");
            parts.Add(current.Config.Name);
            parts.Add(current.ShortState);
            if (current is { IsOnline: true, Status: { } status } && status.State.IsActive() && status.RemainingMinutes > 0)
                parts.Add(Loc.F("%@ left", Format.Duration(status.RemainingMinutes)));
        }
        else parts.Add(Loc.T("Set up to begin"));
        _statusBar.Text = string.Join("  ·  ", parts);
    }

    /// <summary>kamug's title bar tools beside the mark: the side panel, the pin, and the rest behind "•••".</summary>
    private StackPanel Tools()
    {
        ChromeButton Tool(string glyph, string name, Action click)
        {
            var button = new ChromeButton { Width = 36, Height = 32, Padding = new Thickness(0), Content = Icons.Glyph(glyph, 16, ThemeKeys.TextPrimary), Margin = new Thickness(0, 0, 2, 0) };
            AutomationProperties.SetName(button, name);
            Ui.Tip(button, name);
            button.Click += (_, _) => click();
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            return button;
        }
        _panelButton = Tool("\uE700", Loc.T("Side panel"), () =>
        {
            var show = _sidebarCard.Visibility != Visibility.Visible;
            _settings.Set(WindowSettings.SidebarHidden, !show);
            ShowSidebar(show);
        });
        ChromeButton pin = null!;
        void ShowPin(bool on)
        {
            pin.Content = Icons.Glyph(on ? Icons.Pinned : Icons.Pin, 16, ThemeKeys.TextPrimary);
            Mark(pin, on);
        }
        pin = Tool(Icons.Pin, Loc.T("Keep on top"), () =>
        {
            var on = pin.Selected != true;
            _settings.Set(WindowSettings.Pinned, on);
            ShowPin(on);
            PinChanged?.Invoke(on);
        });
        ShowPin(_settings.Get(WindowSettings.Pinned, false));
        ChromeButton more = null!;
        more = Tool("\uE712", Loc.T("More"), () => MenuPopup.Show(more, Theme, MoreEntries()));
        more.Expanded = false;
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _panelButton, pin, more } };
    }

    /// <summary>The pages (the sidebar may be hidden) and bediz on GitHub.</summary>
    private List<MenuEntry> MoreEntries()
    {
        var entries = AppPages.Order.Where(p => p != AppPage.Fleet || _store.HasMultiplePrinters)
            .Select(p => new MenuEntry(p.Title(), () => Show(p), p == Section)).ToList();
        entries.Add(MenuEntry.Separator);
        entries.Add(new MenuEntry("GitHub", () => W.Open(Website.Home)));
        return entries;
    }

    /// <summary>Just wide enough for the longest page name in this language, within the Mac's sidebar column (190 to
    /// 260): a fixed 248 left a wide empty strip between the names and the page.</summary>
    private double SidebarWidth()
    {
        var family = TryFindResource(ThemeKeys.FontText) as FontFamily ?? new FontFamily("Segoe UI");
        var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var longest = AppPages.Order.Max(page => new FormattedText(page.Title(), CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, typeface, NavItem.LabelSize, Brushes.Black, 1).WidthIncludingTrailingWhitespace);
        return Math.Clamp(Math.Ceiling(longest + NavItem.Chrome), TamgaTheme.Active ? 210 : 190, 260);
    }

    private void PaintBackground()
    {
        if (_transparent) Background = Brushes.Transparent;
        else SetResourceReference(BackgroundProperty, WindowKeys.WindowBackground);
    }

    /// <summary>The app's mark and name on the left, the supporter link on the right (the Mac floats it in the title
    /// bar too); the rest is the window's caption.</summary>
    private Grid TitleStrip()
    {
        var grid = Ui.Columns("Auto", "*", "Auto", "Auto");
        _panelButton = null;
        _windowTitle = null;
        // bediz: as kamug's and yazıt's title bars, the logo's letter alone (the Göktürk "b") in the theme's text
        // colour; the classic look keeps the icon as the taskbar and Start show it.
        FrameworkElement mark;
        if (TamgaTheme.Active)
        {
            var letter = new System.Windows.Shapes.Path
            {
                Data = BedizMark.Letter(17), VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true,
            };
            letter.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, ThemeKeys.TextPrimary);
            mark = letter;
        }
        else
        {
            mark = W.AppIcon(32) is { } icon
                ? new DecorativeImage { Source = icon, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center }
                : Icons.Glyph(Icons.Printer, 14, null, Palette.Brush(Palette.Accent));
            RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
        }
        mark.Margin = new Thickness(14, mark.Margin.Top, 9, 0);
        var name = Ui.Text(Brand.Name, 12, null, ThemeKeys.TextSecondary);
        _appName = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, name }, Visibility = _showsAppName ? Visibility.Visible : Visibility.Collapsed };
        if (TamgaTheme.Active)
        {
            // kamug's: the letter alone, the tools beside it, and what's on (the job) in the middle of the window.
            mark.Margin = new Thickness(26, 0, 14, 0);
            ((StackPanel)_appName).Children.Remove(name);
            ((StackPanel)_appName).Children.Add(Tools());
            _windowTitle = Ui.Text("", 12);
            _windowTitle.HorizontalAlignment = HorizontalAlignment.Center;
            _windowTitle.VerticalAlignment = VerticalAlignment.Center;
            _windowTitle.Margin = new Thickness(200, 0, 200, 0);
            _windowTitle.IsHitTestVisible = false;
            Grid.SetColumnSpan(_windowTitle, 4);
            grid.Children.Add(_windowTitle);
        }
        grid.Children.Add(Ui.At(_appName, 0));
        _supporter = new Region();
        var right = new Border { Child = _supporter.Host, Margin = new Thickness(0, 0, _captionReserve + 12, 0), VerticalAlignment = VerticalAlignment.Center };
        WindowChrome.SetIsHitTestVisibleInChrome(_supporter.Host, true);
        grid.Children.Add(Ui.At(right, 2));
        _minimize = new CaptionButton("\uE921", Loc.T("Minimize"));
        _minimize.Click += (_, _) => MinimizeRequested?.Invoke();
        _maximize = new CaptionButton("\uE922", Loc.T("Maximize"));
        _maximize.Click += (_, _) => MaximizeRequested?.Invoke();
        Maximized = _maximized;
        var close = new CaptionButton("\uE8BB", Loc.T("Close"), closes: true);
        close.Click += (_, _) => CloseRequested?.Invoke();
        _caption = new StackPanel { Orientation = Orientation.Horizontal, Children = { _minimize, _maximize, close }, Visibility = _showsCaption ? Visibility.Visible : Visibility.Collapsed };
        foreach (UIElement button in _caption.Children) WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        grid.Children.Add(Ui.At(_caption, 3));
        return grid;
    }

    private FrameworkElement Sidebar()
    {
        _picker = new Region();
        _footer = new Region();
        var list = new NavList { Margin = TamgaTheme.Active ? new Thickness(8) : new Thickness(4, 4, 4, 0) };
        KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Contained);
        _nav.Clear();
        foreach (var page in AppPages.Order)
        {
            var item = new NavItem(page);
            item.Click += (_, _) => Show(page);
            _nav[page] = item;
            list.Children.Add(item);
        }
        var scroller = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        AutomationProperties.SetName(list, Brand.Name);
        var dock = new DockPanel { LastChildFill = true };
        _picker.Host.Margin = TamgaTheme.Active ? new Thickness(8, 8, 8, 0) : new Thickness(12, 0, 12, 8);
        DockPanel.SetDock(_picker.Host, Dock.Top);
        DockPanel.SetDock(_footer.Host, Dock.Bottom);
        dock.Children.Add(_picker.Host);
        dock.Children.Add(_footer.Host);
        dock.Children.Add(scroller);
        return dock;
    }

    /// <summary>The page on Windows 11's content layer. No wash of the state colour behind the whole page (on a light
    /// layer it tinted everything pink or green): the printer card carries the state, with a glow behind the printer.</summary>
    private FrameworkElement Layer()
    {
        _pageHost = new Border { MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Stretch };
        _scroller = new ScrollViewer
        {
            Content = new Border { Padding = new Thickness(28, 24, 28, 28), Child = _pageHost },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        var content = new Grid { Children = { _scroller } };
        // A group named after the page, so screen readers say where they are on the way in, and the page's buttons
        // aren't mistaken for the sidebar's (the printer picker and an All Printers card share the printer's name).
        var layer = new AccessibleGroup
        {
            CornerRadius = new CornerRadius(8, 0, 0, 0), BorderThickness = new Thickness(1, 1, 0, 0), Child = content,
        };
        _layer = layer;
        layer.SetResourceReference(BackgroundProperty, WindowKeys.LayerFill);
        layer.SetResourceReference(BorderBrushProperty, WindowKeys.LayerStroke);
        return layer;
    }

    // MARK: Routing

    /// <summary>What the selected page shows now (the Mac's MainContentView.page).</summary>
    private (string Route, Func<Page> Make) Route()
    {
        var store = _store;
        var multiple = store.HasMultiplePrinters;
        var configured = store.IsConfigured;
        var id = store.Current?.Id ?? "";
        Page Printer() => new PrinterPage(_ctx);
        Page Setup() => new SetupPage(_ctx, SetupCandidate);
        return Section switch
        {
            AppPage.Fleet when multiple && !AddingPrinter => ("fleet", () => new FleetPage(_ctx)),
            AppPage.Fleet or AppPage.Printer when configured && !AddingPrinter => ("printer|" + id, Printer),
            AppPage.Fleet or AppPage.Printer => ("setup|" + SetupCandidate?.Serial, Setup),
            AppPage.Filament => ("filament", () => new FilamentPage(_ctx)),
            AppPage.History => ("history", () => new HistoryPage(_ctx)),
            AppPage.Tray => ("tray", () => new TrayPage(_ctx)),
            AppPage.Notifications => ("notifications", () => new NotificationsPage(_ctx)),
            AppPage.Printers => ("printers|" + id, () => new PrintersPage(_ctx)),
            AppPage.Widgets => ("widgets", () => new WidgetsPage(_ctx)),
            AppPage.Settings => ("settings", () => new SettingsPage(_ctx)),
            _ => ("about", () => new AboutPage(_ctx)),
        };
    }

    /// <summary>Opens the page a panel button leads to.</summary>
    public void Go(PanelDestination destination, DiscoveredPrinter? printer)
    {
        switch (destination)
        {
            case PanelDestination.Settings: Show(AppPage.Settings); break;
            case PanelDestination.Printers: Show(AppPage.Printers); break;
            case PanelDestination.License: Show(AppPage.About); break;
            case PanelDestination.AddPrinter or PanelDestination.Setup: AddPrinter(printer); break;
            default: Show(AppPage.Printer); break;
        }
    }

    /// <summary>Pages that only show what the store says, with no timer, animation or setup state of their own.</summary>
    private static bool Keepable(Page page) =>
        page is PrinterPage or FleetPage or FilamentPage or HistoryPage or NotificationsPage or PrintersPage or SettingsPage;

    // MARK: Updating

    /// <summary>Redraws from the store: the sidebar, the wash, the page (a new one when the route changed).</summary>
    public void Refresh()
    {
        _pending = false;
        var (route, make) = Route();
        if (route != _route || _page is null)
        {
            if (_page is not null && _pageRoot is not null && Keepable(_page))
            {
                _kept.Add((_route, _page, _pageRoot));
                if (_kept.Count > KeptPages)
                {
                    _kept[0].Page.Dispose();
                    _kept.RemoveAt(0);
                }
            }
            else _page?.Dispose();
            _route = route;
            var kept = _kept.FindIndex(k => k.Route == route);
            if (kept >= 0)
            {
                (_, _page, _pageRoot) = _kept[kept];
                _kept.RemoveAt(kept);
            }
            else
            {
                _page = make();
                _pageRoot = _page.Build();
            }
            _pageHost.Child = _pageRoot;
            _scroller.ScrollToTop();
            AutomationProperties.SetName(_layer, Section == AppPage.Fleet && !_store.HasMultiplePrinters ? AppPage.Printer.Title() : Section.Title());
        }
        FillSidebar();
        if (TamgaTheme.Active) FillStatus();
        else FillSupporter();
        _page.Refresh();
    }

    private void FillSidebar()
    {
        var multiple = _store.HasMultiplePrinters;
        var shown = Section == AppPage.Fleet && !multiple ? AppPage.Printer : Section;
        foreach (var (page, item) in _nav)
        {
            item.Visibility = page == AppPage.Fleet && !multiple ? Visibility.Collapsed : Visibility.Visible;
            item.Showing = page == shown;
        }
        var current = _store.Current;
        if (multiple && current is not null)
        {
            _picker.Show($"{current.Id}|{current.Config.Name}|{current.ShortState}|{Dot(current)}|{ArtKey(current)}", () => new SidebarPicker(_ctx, current));
            _footer.Hide();
        }
        else
        {
            _picker.Hide();
            // bediz: the status bar says it.
            if (TamgaTheme.Active)
            {
                _footer.Hide();
                return;
            }
            var line = FooterLine();
            _footer.Show($"{current?.Id}|{_store.PrinterName}|{line}|{(current is null ? "" : ArtKey(current))}", () => Footer(current, line));
        }
    }

    private static string ArtKey(PrinterSession s) =>
        $"{s.Status?.State}|{s.Status?.Progress / 5}|{s.IsOnline}|{s.ChamberLightOn}|{s.Status?.ActiveSpool?.Color}";

    internal static Color Dot(PrinterSession session)
    {
        if (session.Status is not { } status || !session.IsOnline)
            return session.Phase is PrinterConnection.Phase.Connecting ? Palette.Paused : Palette.WithAlpha(Palette.Failed, 0.8);
        return Palette.For(status);
    }

    private string FooterLine()
    {
        if (!_store.IsConfigured) return Loc.T("Set up to begin");
        if (_store.Current is not { Status: { } s, IsOnline: true }) return _store.LinkSummary;
        return s.State.IsActive() ? $"{s.State.Title()} · {s.Progress}%" : s.State.Title();
    }

    /// <summary>The printer's name and state under the sidebar, when there is only one.</summary>
    private FrameworkElement Footer(PrinterSession? current, string line)
    {
        var art = ArtImage.Element(26, 31);
        ArtImage.Show(art, ArtImage.Scene(current?.Status, current?.Config.ModelName, current?.ChamberLightOn ?? false, dimmed: !(current?.IsOnline ?? false)));
        var name = Ui.Text(_store.IsConfigured ? _store.PrinterName : Loc.T("No printer"), 13, FontWeights.SemiBold);
        var detail = Ui.Text(line, 12, null, ThemeKeys.TextSecondary);
        var grid = Ui.Columns("Auto", "*");
        art.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(Ui.At(art, 0));
        grid.Children.Add(Ui.At(new Stack { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } }, 1));
        grid.Margin = new Thickness(18, 12, 14, 14);
        return Ui.ReadAsOne(grid, $"{name.Text}, {line}");
    }

    /// <summary>bediz on GitHub, where "Support this project" was.</summary>
    private void FillSupporter() =>
        _supporter.Show("github", () =>
        {
            var button = W.Link("GitHub", () => W.Open(Website.Home), "", 12);
            Ui.Tip(button, Website.Home.AbsoluteUri);
            return button;
        });

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_live || _pending) return;
        _pending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.DataBind, () => { if (_pending) Refresh(); });
    }

    private void OnSessionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Watch();
        OnChanged(sender, new PropertyChangedEventArgs(null));
    }

    private void Watch()
    {
        var now = _store.Sessions.ToHashSet();
        foreach (var gone in _watched.Except(now).ToList())
        {
            gone.PropertyChanged -= OnChanged;
            _watched.Remove(gone);
        }
        foreach (var added in now.Except(_watched).ToList())
        {
            added.PropertyChanged += OnChanged;
            _watched.Add(added);
        }
    }

    // MARK: Keyboard

    /// <summary>The Mac's menu shortcuts with Ctrl: pages (Ctrl+0…8), Settings (Ctrl+,), Refresh (Ctrl+R), the chamber
    /// light (Ctrl+L), the camera (Ctrl+K), and Ctrl+W to close.</summary>
    public bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (modifiers != ModifierKeys.Control) return false;
        var digit = key switch
        {
            >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
            >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (key - Key.NumPad0)),
            _ => '\0',
        };
        if (digit != '\0')
        {
            if (AppPages.Order.FirstOrDefault(p => p.Shortcut() == digit) is var page && page.Shortcut() == digit
                && (page != AppPage.Fleet || _store.HasMultiplePrinters))
            {
                Show(page);
                return true;
            }
            return false;
        }
        switch (key)
        {
            case Key.OemComma:
                Show(AppPage.Settings);
                return true;
            case Key.R:
                _store.Refresh();
                return true;
            case Key.L:
                if (_store.Current is { IsOnline: true, Status.ChamberLightOn: not null }) _store.ToggleLight();
                return true;
            case Key.K:
                if (_store.Current is not { ShowsCamera: true } session) return false;
                if (!_services.Offscreen) CameraViews.CameraWindow.Show(session);
                return true;
            case Key.W:
                CloseRequested?.Invoke();
                return true;
            default:
                return false;
        }
    }

    public void Dispose()
    {
        _store.PropertyChanged -= OnChanged;
        ((INotifyCollectionChanged)_store.Sessions).CollectionChanged -= OnSessionsChanged;
        if (_services.Updates is { } updates) updates.PropertyChanged -= OnChanged;
        foreach (var session in _watched) session.PropertyChanged -= OnChanged;
        _watched.Clear();
        _page?.Dispose();
        _page = null;
        foreach (var (_, page, _) in _kept) page.Dispose();
        _kept.Clear();
        _live = false;
    }

    /// <summary>One page in the sidebar: Windows' NavigationView item, with the accent bar when selected.</summary>
    private sealed class NavItem : ChromeButton
    {
        private readonly Border _indicator;

        public static double LabelSize => TamgaTheme.Active ? 13 : 15;
        private readonly TextBlock _label;

        /// <summary>Everything in the sidebar's width but the label: the list's margins (4 + 4), the accent bar (3), the
        /// tile and its margins (8 + 28 + 12), the right padding (8) and some air after the longest name (16).</summary>
        public const double Chrome = 83;

        public NavItem(AppPage page)
        {
            _indicator = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden };
            _indicator.SetResourceReference(BackgroundProperty, ThemeKeys.AccentFill);
            var icon = Tile(page);
            icon.Margin = new Thickness(8, 0, 12, 0);
            var label = _label = Ui.Text(page.Title(), LabelSize);
            var grid = Ui.Columns("Auto", "Auto", "*");
            grid.Children.Add(Ui.At(_indicator, 0));
            grid.Children.Add(Ui.At(icon, 1));
            grid.Children.Add(Ui.At(label, 2));
            Content = grid;
            Height = TamgaTheme.Active ? 36 : 38;
            if (TamgaTheme.Active) CornerRadius = new CornerRadius(6);
            Margin = new Thickness(0, 1, 0, 1);
            Padding = new Thickness(0, 0, 8, 0);
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var shortcut = $"Ctrl+{page.Shortcut()}";
            AutomationProperties.SetName(this, page.Title());
            AutomationProperties.SetAcceleratorKey(this, shortcut);
            Ui.Tip(this, $"{page.Title()} ({shortcut})");
            // A list item screen readers call selected when it's the page on show (NavigationView's items).
            Role = AutomationControlType.ListItem;
            Paint(false);
        }

        /// <summary>The page's icon, white on a rounded tile of its colour lit from above.</summary>
        private static Border Tile(AppPage page)
        {
            // bediz's tamga look: a plain icon in the text colour, as in tamga's sidebar.
            if (TamgaTheme.Active)
                return new Border
                {
                    Width = 28, Height = 28,
                    Child = page == AppPage.Printer ? Icons.Printer3D(18, ThemeKeys.TextPrimary) : Icons.Glyph(page.Glyph(), 17, ThemeKeys.TextPrimary),
                    VerticalAlignment = VerticalAlignment.Center,
                };
            var tint = page.Tint();
            var fill = new LinearGradientBrush(SpoolArt.Mix(tint, Colors.White, 0.16), SpoolArt.Mix(tint, Colors.Black, 0.10), 90);
            fill.Freeze();
            var glyph = Icons.Glyph(page.Glyph(), 15, null, Brushes.White);
            return new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(7), Background = fill, Child = glyph,
                BorderBrush = Palette.Brush(Color.FromArgb(0x26, 0, 0, 0)), BorderThickness = new Thickness(0.5),
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        public bool Showing
        {
            get => Selected == true;
            set
            {
                if (Showing == value) return;
                Paint(value);
            }
        }

        private void Paint(bool showing)
        {
            Selected = showing;
            // kamug's list: the page on show in the text colour and bold, the others a step back.
            if (TamgaTheme.Active)
            {
                _label.FontWeight = showing ? FontWeights.SemiBold : FontWeights.Normal;
                _label.SetResourceReference(TextBlock.ForegroundProperty, showing ? ThemeKeys.TextPrimary : ThemeKeys.TextSecondary);
            }
            _indicator.Visibility = showing ? Visibility.Visible : Visibility.Hidden;
            Look = showing
                ? new ButtonLook(WindowKeys.NavSelected, WindowKeys.NavSelected, WindowKeys.NavPressed)
                : new ButtonLook(null, WindowKeys.NavHover, WindowKeys.NavPressed);
        }
    }

    /// <summary>The sidebar's pages: a list to screen readers.</summary>
    private sealed class NavList : StackPanel
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this, AutomationControlType.List);
    }
}

/// <summary>The printer switcher at the top of the sidebar (the Mac's SidebarPrinterPicker): the drawn printer, its
/// name and state; a click lists every printer and "Add Printer…".</summary>
internal sealed class SidebarPicker : ChromeButton
{
    public SidebarPicker(WindowContext ctx, PrinterSession current)
    {
        var art = ArtImage.Element(26, 31);
        ArtImage.Show(art, ArtImage.Scene(current.Status, current.Config.ModelName, current.ChamberLightOn, dimmed: !current.IsOnline));
        art.Margin = new Thickness(0, 0, 10, 0);
        var name = Ui.Text(current.Config.Name, 13, FontWeights.SemiBold);
        var dot = new Ellipse { Width = 7, Height = 7, Fill = Palette.Brush(WindowView.Dot(current)), Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        var state = Ui.Text(current.ShortState, 12, null, ThemeKeys.TextSecondary);
        var line = Ui.Columns("Auto", "*");
        line.Children.Add(Ui.At(dot, 0));
        line.Children.Add(Ui.At(state, 1));
        var chevrons = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        chevrons.Children.Add(Icons.Glyph("", 8));
        chevrons.Children.Add(Icons.Glyph("", 8));
        var grid = Ui.Columns("Auto", "*", "Auto");
        grid.Children.Add(Ui.At(art, 0));
        grid.Children.Add(Ui.At(new Stack { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, line } }, 1));
        grid.Children.Add(Ui.At(chevrons, 2));
        Content = grid;
        Look = TamgaTheme.Active ? ButtonLook.Subtle : ButtonLook.Card;
        CornerRadius = Metrics.Tile;
        Padding = new Thickness(10, 8, 10, 8);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Expanded = false;
        AutomationProperties.SetName(this, current.Config.Name);
        AutomationProperties.SetItemStatus(this, current.ShortState);
        Ui.Tip(this, Loc.T("Choose a printer"));
        Click += (_, _) =>
        {
            var store = ctx.Store;
            var entries = store.Sessions.Select(s => new MenuEntry(Loc.F("%@ — %@", s.Config.Name, s.ShortState), () => store.Select(s.Id),
                Checked: s.Id == store.Current?.Id)).ToList();
            entries.Add(MenuEntry.Separator);
            entries.Add(new MenuEntry(Loc.T("Add Printer…"), () => ctx.AddPrinter(null)));
            MenuPopup.Show(this, ctx.Theme, entries);
        };
    }
}
