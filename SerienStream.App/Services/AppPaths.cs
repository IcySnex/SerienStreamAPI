namespace SerienStream.App.Services;

public static class AppPaths
{
    public static string Root
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
                return Path.Combine(home, "Library", "Application Support", "SerienStream");
            if (OperatingSystem.IsWindows())
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "SerienStream");
            return Path.Combine(home, ".config", "SerienStream");
        }
    }

    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string HistoryFile => Path.Combine(Root, "history.json");
    public static string QueueFile => Path.Combine(Root, "queue.json");

    public static void EnsureRoot() => Directory.CreateDirectory(Root);
}
