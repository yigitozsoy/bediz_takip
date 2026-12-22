namespace BambuBar.Platform;

/// <summary>
/// bediz was called beta until 1.0, and kept its data in <c>%APPDATA%\BetaMonitor</c> (settings, history) and
/// <c>%LOCALAPPDATA%\BetaMonitor</c> (widgets, logs, downloaded updates). At startup each is renamed to <c>bediz</c>
/// once (<see cref="Brand.MigrateFolder"/>): only when the new folder doesn't exist yet, never overwriting or deleting.
/// When a rename fails (a file held open), that run keeps using the old folder (<see cref="Brand.DataFolder"/>) and
/// the next start tries again. The widget host repairs the absolute paths beta's Rainmeter files carried
/// (<see cref="Widgets.WidgetHost"/>); access codes are read from beta's credentials too (<see cref="CredentialStore"/>).
/// </summary>
public static class LegacyData
{
    public static void Migrate()
    {
        foreach (var root in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            var path = Environment.GetFolderPath(root);
            if (path.Length > 0) Brand.MigrateFolder(path);
        }
    }
}
