using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ConsoleMode.Features.Launchers.Steam;

internal sealed class SteamLibraryLocator
{
    private string? _librariesRoot;
    private DateTime _librariesFileMtime;
    private List<string>? _librariesCache;

    public string? GetSteamPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return key?.GetValue("SteamPath") as string;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to read Steam path from registry", ex);
            return null;
        }
    }

    public IReadOnlyList<string> GetLibraries(string root)
    {
        var libraryFile = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        var mtime = File.Exists(libraryFile) ? File.GetLastWriteTimeUtc(libraryFile) : DateTime.MinValue;

        if (_librariesCache is not null &&
            string.Equals(_librariesRoot, root, StringComparison.OrdinalIgnoreCase) &&
            _librariesFileMtime == mtime)
        {
            return _librariesCache;
        }

        var libraries = new List<string> { root };

        try
        {
            if (File.Exists(libraryFile))
            {
                var content = File.ReadAllText(libraryFile);
                foreach (Match match in Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\""))
                {
                    libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to read libraryfolders.vdf at {libraryFile}", ex);
        }

        _librariesRoot = root;
        _librariesFileMtime = mtime;
        _librariesCache = libraries.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return _librariesCache;
    }
}
