namespace BambuBar.Core;

/// <summary>
/// bediz's identity in one place. bediz is a fork of Bambu Bar (MIT, © NINA LABS, LLC); the code keeps
/// Bambu Bar's namespaces and catalog keys so upstream changes still merge, and shows this name instead.
/// bediz was called beta (and, in its first test build, Beta Monitor) until 1.0: the Legacy names below are what that
/// build left on a PC, read once to carry the person's settings, history, widgets and access codes over.
/// </summary>
public static class Brand
{
    /// <summary>The name people see (always lowercase; tamga family: kamug, yazıt, erk, bediz).</summary>
    public const string Name = "bediz";
    /// <summary>The folder under %APPDATA% and %LOCALAPPDATA%; also the Credential Manager prefix.</summary>
    public const string Folder = "bediz";
    /// <summary>beta's folder name (and credential prefix), migrated to <see cref="Folder"/> at startup.</summary>
    public const string LegacyFolder = "BetaMonitor";
    /// <summary>The exe beside the app's files.</summary>
    public const string Exe = "bediz.exe";
    /// <summary>The link scheme toasts and widgets open (<c>bediz://printer/&lt;serial&gt;</c>).</summary>
    public const string Scheme = "bediz";
    /// <summary>Windows' AppUserModelID: toasts, notification settings, the taskbar button.</summary>
    public const string AppUserModelId = "tamga.bediz";
    /// <summary>The GitHub repository ("owner/name"): links, issues and the update feed. It was beta_monitor until
    /// bediz 1.0; GitHub redirects the old name, so copies installed before that still find their updates.</summary>
    public const string Repository = "yigitozsoy/bediz_takip";
    /// <summary>The upstream project's name, for the credit on the About page.</summary>
    public const string Upstream = "Bambu Bar";

    /// <summary>Turkish case endings after the name. "Bambu Bar" takes back-vowel endings ('ı, 'a, 'da); "bediz"
    /// (last vowel i, ends in voiced z) takes the front ones ("Bambu Bar'ı" → "bediz'i", "Bambu Bar'da" → "bediz'de").
    /// Longest first.</summary>
    private static readonly (string Upstream, string Name)[] TurkishEndings =
    [
        ("'dan", "'den"), ("'da", "'de"), ("'ın", "'in"), ("'ı", "'i"), ("'a", "'e"),
    ];

    /// <summary>A catalog text with the upstream name swapped for <see cref="Name"/>.</summary>
    public static string Apply(string text)
    {
        if (!text.Contains(Upstream, StringComparison.Ordinal)) return text;
        foreach (var (from, to) in TurkishEndings)
            text = text.Replace(Upstream + from, Name + to, StringComparison.Ordinal);
        return text.Replace(Upstream, Name, StringComparison.Ordinal);
    }

    /// <summary>The app's folder under <paramref name="root"/> (%APPDATA% or %LOCALAPPDATA%): <see cref="Folder"/>,
    /// or beta's <see cref="LegacyFolder"/> while that one couldn't be renamed yet (then this run keeps using it).</summary>
    public static string DataFolder(string root)
    {
        var current = Path.Combine(root, Folder);
        var legacy = Path.Combine(root, LegacyFolder);
        return !Directory.Exists(current) && Directory.Exists(legacy) ? legacy : current;
    }

    /// <summary>Renames beta's folder under <paramref name="root"/> to bediz's, once: only when the old one exists and
    /// the new one doesn't, so nothing is ever overwritten or deleted. A failure (a file held open) leaves both as
    /// they were; <see cref="DataFolder"/> then returns the old one, and the next start tries again.</summary>
    public static bool MigrateFolder(string root)
    {
        var current = Path.Combine(root, Folder);
        var legacy = Path.Combine(root, LegacyFolder);
        if (Directory.Exists(current) || !Directory.Exists(legacy)) return false;
        try
        {
            Directory.Move(legacy, current);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
