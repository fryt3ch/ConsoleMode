using System.Text.RegularExpressions;

namespace ConsoleMode.Features.Launchers.Steam;

internal sealed class SteamManifestReader
{
    private readonly Dictionary<string, (DateTime MtimeUtc, SteamGame Game)> _manifestCache =
        new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<SteamGame> ReadInstalledApps(string root, SteamLibraryLocator locator)
    {
        var result = new List<SteamGame>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var library in locator.GetLibraries(root))
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps))
            {
                continue;
            }

            foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                seen.Add(manifest);

                try
                {
                    var mtime = File.GetLastWriteTimeUtc(manifest);
                    if (_manifestCache.TryGetValue(manifest, out var cached) && cached.MtimeUtc == mtime)
                    {
                        result.Add(cached.Game);
                        continue;
                    }

                    var text = File.ReadAllText(manifest);
                    var idMatch = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"");
                    if (!idMatch.Success || !ulong.TryParse(idMatch.Groups[1].Value, out var appId))
                    {
                        continue;
                    }

                    var nameMatch = Regex.Match(text, "\"name\"\\s+\"([^\"]*)\"");
                    var name = nameMatch.Success ? nameMatch.Groups[1].Value : string.Empty;
                    var game = new SteamGame(appId, name, "Steam");

                    _manifestCache[manifest] = (mtime, game);
                    result.Add(game);
                }
                catch (Exception ex)
                {
                    AppLogger.Error($"Failed to parse appmanifest {manifest}", ex);
                }
            }
        }

        foreach (var stale in _manifestCache.Keys.Where(path => !seen.Contains(path)).ToArray())
        {
            _manifestCache.Remove(stale);
        }

        return result;
    }
}
