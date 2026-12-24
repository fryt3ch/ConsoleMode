namespace ConsoleMode.Infrastructure;

public static class AppPaths
{
    private const string RootDirectoryName = "frytech.ConsoleMode";
    private const string LegacyRootDirectoryName = "ConsoleModeSwitcher";

    public static string BaseDir => AppContext.BaseDirectory;

    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        RootDirectoryName);

    public static string InstallDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        RootDirectoryName);

    public static string LegacyRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        LegacyRootDirectoryName);

    public static bool MigratedLegacy { get; private set; }
    public static string? MigrationError { get; private set; }

    public static string ConfigPath => Path.Combine(Root, "config.json");
    public static string PlayniteGamesCachePath => Path.Combine(Root, "playnite-games.json");
    public static string ProfilesDir => Path.Combine(Root, "profiles");
    public static string LogDirectory => Path.Combine(Root, "logs");
    public static string LogPath => Path.Combine(LogDirectory, "app.log");

    public static void MigrateLegacyIfNeeded()
    {
        MigratedLegacy = false;
        MigrationError = null;

        try
        {
            if (!Directory.Exists(LegacyRoot) ||
                string.Equals(LegacyRoot, Root, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!Directory.Exists(Root))
            {
                try
                {
                    Directory.Move(LegacyRoot, Root);
                    MigratedLegacy = true;
                    return;
                }
                catch
                {
                    // Fall back to copying if the legacy folder cannot be moved.
                }
            }

            var copyError = MigrationError;
            MigratedLegacy = CopyMissingEntries(LegacyRoot, Root, ref copyError);
            MigrationError = copyError;

            if (MigrationError is null)
            {
                try
                {
                    Directory.Delete(LegacyRoot, recursive: true);
                }
                catch
                {
                    // Keep the legacy folder if it cannot be removed.
                }
            }
        }
        catch (Exception ex)
        {
            MigrationError = ex.Message;
        }
    }

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(ProfilesDir);
        Directory.CreateDirectory(LogDirectory);
    }

    private static bool CopyMissingEntries(string source, string destination, ref string? error)
    {
        var copiedAny = false;
        Directory.CreateDirectory(destination);

        foreach (var sourceDir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            try
            {
                var relative = Path.GetRelativePath(source, sourceDir);
                Directory.CreateDirectory(Path.Combine(destination, relative));
            }
            catch (Exception ex)
            {
                error ??= ex.Message;
            }
        }

        foreach (var sourceFile in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            try
            {
                var relative = Path.GetRelativePath(source, sourceFile);
                var target = Path.Combine(destination, relative);
                if (File.Exists(target))
                {
                    continue;
                }

                var directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.Copy(sourceFile, target, overwrite: false);
                copiedAny = true;
            }
            catch (Exception ex)
            {
                error ??= ex.Message;
            }
        }

        return copiedAny;
    }
}
