namespace RedrixMirror;

/// <summary>
/// Where the settings live. Not next to the executable, which is where they used to live and
/// is why they had to be entered again after every update: each version installs into its own
/// folder, so the old settings stayed behind with the old build. They now live in the user's
/// profile, outside anything an installer replaces, and survive updates and reinstalls.
///
/// %LOCALAPPDATA%\RedrixMirror rather than %APPDATA%: these are machine-specific settings -
/// which monitor, which GPU, which cores - and following a roaming profile onto another PC
/// would carry over answers that are wrong there.
/// </summary>
internal static class UserData
{
    /// <summary>The settings folder, created on first use. Falls back to the app folder if the
    /// profile cannot be written to, so the app still runs from a read-only or odd location.</summary>
    public static string Dir { get; } = Resolve();

    public static string Config => Path.Combine(Dir, "mirror_config.json");
    public static string AppSettings => Path.Combine(Dir, "app_settings.json");
    public static string Log => Path.Combine(Dir, "mirror.log");

    private static string Resolve()
    {
        try
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(root))
            {
                string dir = Path.Combine(root, "RedrixMirror");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
        catch { /* fall through */ }
        return AppContext.BaseDirectory;
    }

    /// <summary>
    /// First run after moving house: copy settings left next to the executable by an older
    /// version, so an update does not silently reset everything. Copy, never move - the old
    /// build keeps working if it is run again, and nothing is destroyed if this misfires.
    /// Runs once; an existing file in the profile is never overwritten.
    /// </summary>
    public static void MigrateFromAppFolder()
    {
        try
        {
            string old = AppContext.BaseDirectory;
            if (string.Equals(Path.GetFullPath(old).TrimEnd(Path.DirectorySeparatorChar),
                              Path.GetFullPath(Dir).TrimEnd(Path.DirectorySeparatorChar),
                              StringComparison.OrdinalIgnoreCase))
                return;

            foreach (var name in new[] { "mirror_config.json", "app_settings.json" })
            {
                string from = Path.Combine(old, name);
                string to = Path.Combine(Dir, name);
                if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
            }
        }
        catch { /* settings simply start at their defaults - not worth failing a launch over */ }
    }
}
