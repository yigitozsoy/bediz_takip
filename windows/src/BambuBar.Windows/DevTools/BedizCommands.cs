using System.Globalization;
using System.Text;
using BambuBar.AppWindow;
using BambuBar.CameraViews;
using BambuBar.Core;
using BambuBar.Core.App;
using BambuBar.Core.Model;
using BambuBar.Theme;

namespace BambuBar.DevTools;

/// <summary>What the commands reach in the running app.</summary>
public sealed class ConsoleServices
{
    public required PrinterStore Store { get; init; }
    public required AppSettings Settings { get; init; }
    public required Func<AppPage?, MainWindow?> ShowWindow { get; init; }
    public required Action TogglePanel { get; init; }
}

/// <summary>
/// bediz's console commands. Reading (printers, status, history, prefs), the connection (connect, disconnect, refresh,
/// search) and the view (go, panel, camera, theme, accent). Nothing that moves the printer or stops / pauses a print:
/// those stay behind the app's own buttons and their confirmation.
/// </summary>
public static class BedizCommands
{
    private static string T(string tr, string en) => ConsoleText.T(tr, en);

    private static readonly Dictionary<string, AppPage> Pages = new()
    {
        ["fleet"] = AppPage.Fleet, ["printer"] = AppPage.Printer, ["filament"] = AppPage.Filament,
        ["history"] = AppPage.History, ["tray"] = AppPage.Tray, ["notifications"] = AppPage.Notifications,
        ["printers"] = AppPage.Printers, ["widgets"] = AppPage.Widgets, ["settings"] = AppPage.Settings,
        ["about"] = AppPage.About,
    };

    public static ConsoleCommands Build(ConsoleServices s)
    {
        var c = new ConsoleCommands();
        var store = s.Store;
        IEnumerable<string> PrinterPool() => store.Sessions.Select(p => p.Config.Name).Concat(store.Sessions.Select(p => p.Id));

        c.Add("printers", "printers", () => T("yazıcılar: seri no, ad, model, adres, durum", "printers: serial, name, model, address, state"),
            _ =>
            {
                if (store.Sessions.Count == 0) return T("yazıcı yok", "no printers");
                var current = store.Current?.Id;
                return Table(store.Sessions.Select(p => new[]
                {
                    (p.Id == current ? "* " : "  ") + p.Id, p.Config.Name, p.Config.ModelName, p.Config.Host, p.ShortState,
                }));
            }, PrinterPool);

        c.Add("status", "status [printer]", () => T("durum: iş, yüzde, kalan süre, sıcaklıklar", "status: job, percent, time left, temperatures"),
            args => Status(Find(store, args)), PrinterPool);

        c.Add("select", "select <printer>", () => T("seçili yazıcıyı değiştir", "change the selected printer"), args =>
        {
            if (args.Length == 0) throw new ConsoleError(T("kullanım: select <yazıcı>", "usage: select <printer>"));
            var p = Find(store, args);
            store.Select(p.Id);
            return T($"seçildi: {p.Config.Name}", $"selected: {p.Config.Name}");
        }, PrinterPool);

        c.Add("connect", "connect [printer]", () => T("kayıtlı kodla yeniden bağlan", "reconnect with the saved code"), args =>
        {
            var p = Find(store, args);
            if (p.IsDemo) throw new ConsoleError(T("örnek yazıcı", "demo printer"));
            if (p.AccessCode is null) throw new ConsoleError(T("kayıtlı erişim kodu yok", "no saved access code"));
            p.Restart();
            return T($"{p.Config.Name}: bağlanılıyor", $"{p.Config.Name}: connecting");
        }, PrinterPool);

        c.Add("disconnect", "disconnect [printer]", () => T("bağlantıyı kes (baskıya dokunmaz)", "drop the connection (the print goes on)"), args =>
        {
            var p = Find(store, args);
            p.Stop();
            return T($"{p.Config.Name}: bağlantı kesildi (connect ile geri gelir)", $"{p.Config.Name}: disconnected (connect brings it back)");
        }, PrinterPool);

        c.Add("refresh", "refresh [printer]", () => T("yazıcıdan tam durumu iste", "ask the printer for its full status"), args =>
        {
            var p = Find(store, args);
            p.Refresh();
            return T($"{p.Config.Name}: istendi", $"{p.Config.Name}: asked");
        }, PrinterPool);

        c.Add("search", "search", () => T("ağda yazıcı ara", "look for printers on the network"), _ =>
        {
            store.SearchForPrinters();
            return T("aranıyor", "searching");
        });

        c.Add("camera", "camera [printer]", () => T("kamera penceresini aç", "open the camera window"), args =>
        {
            var p = Find(store, args);
            if (!p.ShowsCamera) throw new ConsoleError(T("bu yazıcının kamerası kapalı", "this printer's camera is off"));
            CameraWindow.Show(p);
            return T($"{p.Config.Name}: kamera", $"{p.Config.Name}: camera");
        }, PrinterPool);

        c.Add("go", "go <page>", () => T("pencerede sayfa aç: " + string.Join(", ", Pages.Keys), "open a page: " + string.Join(", ", Pages.Keys)), args =>
        {
            if (args.Length == 0) { s.ShowWindow(null); return ""; }
            if (!Pages.TryGetValue(args[0].ToLowerInvariant(), out var page))
                throw new ConsoleError(T($"sayfa yok: {args[0]} ({string.Join(", ", Pages.Keys)})", $"no page: {args[0]} ({string.Join(", ", Pages.Keys)})"));
            s.ShowWindow(page);
            return page.Title();
        }, () => Pages.Keys);

        c.Add("panel", "panel", () => T("tepsi panelini aç / kapat", "open / close the tray panel"), _ =>
        {
            s.TogglePanel();
            return "";
        });

        c.Add("theme", "theme [name]", () => T("tema (adsız: liste)", "theme (no name: the list)"), args =>
        {
            if (args.Length == 0)
                return Table(ThemeIds().Select(id => new[] { (id == TamgaTheme.VariantId ? "* " : "  ") + id, ThemeLabel(id) }));
            var id = args[0].ToLowerInvariant();
            if (!ThemeIds().Contains(id)) throw new ConsoleError(T($"tema yok: {args[0]}", $"no theme: {args[0]}"));
            TamgaTheme.SetVariant(id);
            return T($"tema: {ThemeLabel(id)}", $"theme: {ThemeLabel(id)}");
        }, ThemeIds);

        c.Add("accent", "accent [name|#rrggbb]", () => T("vurgu rengi (adsız: liste)", "accent color (no name: the list)"), args =>
        {
            if (args.Length == 0)
                return Table(TamgaTheme.Accents.Select(a => new[] { (a.Id == TamgaTheme.AccentId ? "* " : "  ") + a.Id, TamgaTheme.AccentLabel(a.Id) }))
                    + (TamgaTheme.AccentId.StartsWith('#') ? "\n* " + TamgaTheme.AccentId : "");
            var id = args[0].ToLowerInvariant();
            if (TamgaTheme.ParseAccent(id) is null) throw new ConsoleError(T($"renk yok: {args[0]}", $"no color: {args[0]}"));
            TamgaTheme.SetAccent(id);
            return T($"vurgu: {TamgaTheme.AccentLabel(id)}", $"accent: {TamgaTheme.AccentLabel(id)}");
        }, () => TamgaTheme.Accents.Select(a => a.Id));

        c.Add("pref", "pref [key [json|-]]", () => T("ayarlar: liste / oku / yaz (- siler; bazıları yeniden başlatınca)",
            "settings: list / read / write (- removes; some need a restart)"), args =>
        {
            var settings = s.Settings;
            if (args.Length == 0)
                return string.Join('\n', settings.AllKeys().Select(k => k + " = " + Short(settings.RawJson(k) ?? "")));
            if (args.Length == 1)
                return settings.RawJson(args[0]) ?? throw new ConsoleError(T($"ayar yok: {args[0]}", $"no such setting: {args[0]}"));
            var value = string.Join(' ', args.Skip(1));
            settings.SetRawJson(args[0], value == "-" ? null : value);
            return args[0] + " = " + (settings.RawJson(args[0]) ?? "—");
        }, () => s.Settings.AllKeys());

        c.Add("history", "history [n]", () => T("son baskılar (varsayılan 10)", "recent prints (10 by default)"), args =>
        {
            var n = args.Length > 0 && int.TryParse(args[0], out var count) && count > 0 ? count : 10;
            var jobs = store.History.OrderByDescending(j => j.StartedAt).Take(n).ToList();
            if (jobs.Count == 0) return T("geçmiş boş", "no history");
            var names = store.Sessions.ToDictionary(p => p.Id, p => p.Config.Name);
            return Table(jobs.Select(j => new[]
            {
                j.StartedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                j.PrinterSerial is { } serial && names.TryGetValue(serial, out var name) ? name : j.PrinterSerial ?? "—",
                j.Outcome.Title(),
                j.EndedAt is { } end ? Duration((int)(end - j.StartedAt).TotalMinutes) : "—",
                j.Name,
            }));
        });

        c.Add("version", "version", () => T("sürüm", "version"), _ => $"{Brand.Name} {AppVersion.Marketing}");
        return c;
    }

    private static IEnumerable<string> ThemeIds() =>
        new[] { TamgaTheme.System }.Concat(TamgaTheme.Variants.Select(v => v.Id)).Append(TamgaTheme.Classic);

    private static string ThemeLabel(string id) => id switch
    {
        TamgaTheme.System => T("Windows ile aynı", "Same as Windows"),
        TamgaTheme.Classic => T("Klasik (Bambu Bar)", "Classic (Bambu Bar)"),
        _ => TamgaTheme.Variants.FirstOrDefault(v => v.Id == id) is { } v ? TamgaTheme.Label(v) : id,
    };

    /// <summary>The printer named by the first word (serial, name, or the start of either); the selected one without.</summary>
    private static PrinterSession Find(PrinterStore store, string[] args)
    {
        if (args.Length == 0)
            return store.Current ?? throw new ConsoleError(T("yazıcı yok", "no printers"));
        var key = string.Join(' ', args);
        var sessions = store.Sessions.ToList();
        var exact = sessions.FirstOrDefault(p => p.Id.Equals(key, StringComparison.OrdinalIgnoreCase)
                                                 || p.Config.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var partial = sessions.Where(p => p.Id.StartsWith(key, StringComparison.OrdinalIgnoreCase)
                                          || p.Config.Name.Contains(key, StringComparison.OrdinalIgnoreCase)).ToList();
        return partial.Count switch
        {
            1 => partial[0],
            0 => throw new ConsoleError(T($"yazıcı yok: {key}", $"no printer: {key}")),
            _ => throw new ConsoleError(T($"birden çok yazıcı: {string.Join(", ", partial.Select(p => p.Config.Name))}",
                $"more than one printer: {string.Join(", ", partial.Select(p => p.Config.Name))}")),
        };
    }

    private static string Status(PrinterSession p)
    {
        var lines = new List<string[]>
        {
            new[] { T("yazıcı", "printer"), $"{p.Config.Name} ({p.Config.ModelName}, {p.Id})" },
            new[] { T("bağlantı", "link"), $"{p.LinkSummary} · {p.Config.Host}" },
        };
        if (p.Status is not { } st)
        {
            lines.Add([T("durum", "state"), T("henüz rapor yok", "no report yet")]);
            return Table(lines);
        }
        lines.Add([T("durum", "state"), st.State.Title()]);
        if (st.State.IsActive() || st.State is JobState.Finished or JobState.Failed)
        {
            if (st.JobName.Length > 0) lines.Add([T("iş", "job"), st.JobName]);
            lines.Add([T("ilerleme", "progress"), T($"%{st.Progress}", $"{st.Progress}%")]);
            if (st.State.IsActive()) lines.Add([T("kalan", "left"), Duration(st.RemainingMinutes)]);
            if (st.TotalLayers > 0) lines.Add([T("katman", "layer"), $"{st.Layer} / {st.TotalLayers}"]);
        }
        lines.Add([T("nozul", "nozzle"), Temp(st.Nozzle)]);
        if (st.SecondNozzle is { } second) lines.Add([T("2. nozul", "nozzle 2"), Temp(second)]);
        lines.Add([T("tabla", "bed"), Temp(st.Bed)]);
        if (st.Chamber is { } chamber)
            lines.Add([T("hazne", "chamber"), st.ChamberTarget is { } target and > 0 ? $"{chamber:0}° → {target:0}°" : $"{chamber:0}°"]);
        if (st.WifiSignal is { } wifi) lines.Add(["wi-fi", $"{wifi} dBm"]);
        if (st.Firmware is { Length: > 0 } firmware) lines.Add([T("yazılım", "firmware"), firmware]);
        return Table(lines);
    }

    private static string Temp(Temperature t) =>
        t.Target > 0 ? $"{t.Current:0}° → {t.Target:0}°" : $"{t.Current:0}°";

    private static string Duration(int minutes)
    {
        if (minutes <= 0) return "—";
        var h = minutes / 60;
        var m = minutes % 60;
        return h > 0 ? T($"{h} sa {m} dk", $"{h} h {m} min") : T($"{m} dk", $"{m} min");
    }

    private static string Short(string json) => json.Length > 80 ? json[..77] + "…" : json;

    /// <summary>Rows in columns (the console's font is monospaced); the last column runs on.</summary>
    private static string Table(IEnumerable<string[]> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0) return "";
        var columns = list.Max(r => r.Length);
        var widths = Enumerable.Range(0, columns).Select(i => list.Max(r => i < r.Length ? r[i].Length : 0)).ToArray();
        var text = new StringBuilder();
        foreach (var row in list)
        {
            if (text.Length > 0) text.Append('\n');
            for (var i = 0; i < row.Length; i++)
                text.Append(i == row.Length - 1 ? row[i] : row[i].PadRight(widths[i] + 2));
        }
        return text.ToString();
    }
}
