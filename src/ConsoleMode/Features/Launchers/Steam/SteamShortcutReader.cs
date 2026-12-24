using Microsoft.Win32;

namespace ConsoleMode.Features.Launchers.Steam;

internal sealed class SteamShortcutReader
{
    private readonly object _cacheGate = new();
    private readonly Dictionary<string, (DateTime MtimeUtc, long Length, IReadOnlyList<SteamGame> Games)> _shortcutCache =
        new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<SteamGame> ReadShortcutApps(string root)
    {
        var result = new List<SteamGame>();
        var files = new List<string>();

        int activeUser = 0;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
            if (key?.GetValue("ActiveUser") is { } raw)
            {
                activeUser = Convert.ToInt32(raw);
            }
        }
        catch
        {
            // ignore
        }

        if (activeUser > 0)
        {
            files.Add(Path.Combine(root, "userdata", activeUser.ToString(), "config", "shortcuts.vdf"));
        }
        else
        {
            var userData = Path.Combine(root, "userdata");
            if (Directory.Exists(userData))
            {
                foreach (var directory in Directory.EnumerateDirectories(userData))
                {
                    files.Add(Path.Combine(directory, "config", "shortcuts.vdf"));
                }
            }
        }

        foreach (var file in files.Where(File.Exists))
        {
            try
            {
                var info = new FileInfo(file);
                lock (_cacheGate)
                {
                    if (_shortcutCache.TryGetValue(file, out var cached) &&
                        cached.MtimeUtc == info.LastWriteTimeUtc &&
                        cached.Length == info.Length)
                    {
                        result.AddRange(cached.Games);
                        continue;
                    }
                }

                var data = ReadShortcutVdf(file);
                var games = new List<SteamGame>();

                foreach (var value in data.Values)
                {
                    if (value is not Dictionary<string, object?> shortcut)
                    {
                        continue;
                    }

                    if (!shortcut.TryGetValue("appid", out var rawAppId) || rawAppId is null)
                    {
                        continue;
                    }

                    var appId = ToAppId(rawAppId);
                    if (appId == 0)
                    {
                        continue;
                    }

                    var name = shortcut.TryGetValue("AppName", out var rawName)
                        ? rawName?.ToString() ?? string.Empty
                        : string.Empty;

                    games.Add(new SteamGame(appId, name, "Shortcut"));
                }

                lock (_cacheGate)
                {
                    _shortcutCache[file] = (info.LastWriteTimeUtc, info.Length, games);
                }

                result.AddRange(games);
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Failed to parse shortcuts {file}", ex);
            }
        }

        return result;
    }

    private static uint ToAppId(object raw) => raw switch
    {
        int value => unchecked((uint)value),
        uint value => value,
        long value => unchecked((uint)value),
        ulong value => unchecked((uint)value),
        _ => uint.TryParse(raw.ToString(), out var parsed) ? parsed : 0,
    };

    private static Dictionary<string, object?> ReadShortcutVdf(string path)
    {
        var reader = new VdfBinaryReader(File.ReadAllBytes(path));
        reader.Position = 1;
        _ = reader.ReadCString();
        return reader.ReadNode();
    }
}
