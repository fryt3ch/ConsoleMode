using Microsoft.Win32;

namespace ConsoleMode.Features.Launchers.Playnite;

public static class PlayniteLocator
{
    public const string FullscreenExeName = "Playnite.FullscreenApp.exe";
    public const string DesktopExeName = "Playnite.DesktopApp.exe";

    public static string? GetFullscreenExe(AppSettings settings)
    {
        return GetConfiguredFullscreenExe(settings.PlaynitePath) ?? GetAutoDetectedFullscreenExe();
    }

    public static string? GetConfiguredFullscreenExe(string? configuredPath)
    {
        return ResolveExe(configuredPath, FullscreenExeName);
    }

    public static string? GetAutoDetectedFullscreenExe()
    {
        foreach (var directory in GetCandidateDirectories())
        {
            var exe = CombineExisting(directory, FullscreenExeName);
            if (exe is not null)
            {
                return exe;
            }
        }

        return null;
    }

    public static string? GetDesktopExe(AppSettings settings)
    {
        var fullscreen = GetFullscreenExe(settings);
        if (fullscreen is not null)
        {
            var sibling = CombineExisting(Path.GetDirectoryName(fullscreen), DesktopExeName);
            if (sibling is not null)
            {
                return sibling;
            }
        }

        var configured = ResolveExe(settings.PlaynitePath, DesktopExeName);
        if (configured is not null)
        {
            return configured;
        }

        foreach (var directory in GetCandidateDirectories())
        {
            var exe = CombineExisting(directory, DesktopExeName);
            if (exe is not null)
            {
                return exe;
            }
        }

        return null;
    }

    public static string? GetLibraryDatabasePath(AppSettings settings)
    {
        var fullscreen = GetFullscreenExe(settings);
        if (fullscreen is not null)
        {
            var directory = Path.GetDirectoryName(fullscreen);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                var portableLibrary = Path.Combine(directory, "library", "games.db");
                if (File.Exists(portableLibrary))
                {
                    return portableLibrary;
                }
            }
        }

        var appDataLibrary = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Playnite",
            "library",
            "games.db");

        return File.Exists(appDataLibrary) ? appDataLibrary : null;
    }

    private static string? ResolveExe(string? configured, string exeName)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        var path = Environment.ExpandEnvironmentVariables(configured.Trim().Trim('"'));
        if (File.Exists(path))
        {
            var fullPath = Path.GetFullPath(path);
            var fileName = Path.GetFileName(fullPath);
            if (string.Equals(fileName, exeName, StringComparison.OrdinalIgnoreCase))
            {
                return fullPath;
            }

            if (string.Equals(fileName, FullscreenExeName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, DesktopExeName, StringComparison.OrdinalIgnoreCase))
            {
                return CombineExisting(Path.GetDirectoryName(fullPath), exeName);
            }

            return null;
        }

        if (Directory.Exists(path))
        {
            return CombineExisting(path, exeName);
        }

        return null;
    }

    private static string? CombineExisting(string? directory, string exeName)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        var path = Path.Combine(directory, exeName);
        return File.Exists(path) ? path : null;
    }

    private static IEnumerable<string> GetCandidateDirectories()
    {
        var candidates = new List<string>();

        void Add(string? directory)
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                candidates.Add(directory);
            }
        }

        foreach (var uninstallKey in new[]
                 {
                     @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Playnite",
                     @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Playnite",
                 })
        {
            Add(ReadRegistryString(Registry.CurrentUser, uninstallKey, "InstallLocation"));
            Add(ReadRegistryString(Registry.LocalMachine, uninstallKey, "InstallLocation"));
        }

        foreach (var valueName in new[] { "InstallDir", "InstallPath", "Path" })
        {
            Add(ReadRegistryString(Registry.CurrentUser, @"Software\Playnite", valueName));
            Add(ReadRegistryString(Registry.LocalMachine, @"Software\Playnite", valueName));
            Add(ReadRegistryString(Registry.LocalMachine, @"Software\WOW6432Node\Playnite", valueName));
        }

        var protocolCommand = ReadRegistryString(Registry.ClassesRoot, @"playnite\shell\open\command", string.Empty);
        if (!string.IsNullOrWhiteSpace(protocolCommand))
        {
            var exePath = ExtractExecutablePath(protocolCommand);
            if (exePath is not null)
            {
                Add(Path.GetDirectoryName(exePath));
            }
        }

        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Playnite"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Playnite"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Playnite"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Playnite"));

        return candidates.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string? ReadRegistryString(RegistryKey root, string subKey, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            if (key is null)
            {
                return null;
            }

            return key.GetValue(valueName) as string;
        }
        catch
        {
            return null;
        }
    }

    private static string? ExtractExecutablePath(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed[0] == '"')
        {
            var closing = trimmed.IndexOf('"', 1);
            return closing > 1 ? trimmed[1..closing] : trimmed.Trim('"');
        }

        var exeIndex = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIndex > 0)
        {
            return trimmed[..(exeIndex + 4)];
        }

        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }
}
