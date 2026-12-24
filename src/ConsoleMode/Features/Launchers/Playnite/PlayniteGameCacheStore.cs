using System.Text.Json;

namespace ConsoleMode.Features.Launchers.Playnite;

public sealed class PlayniteGameCacheFile
{
    public string LibraryPath { get; set; } = string.Empty;
    public DateTime UpdatedUtc { get; set; }
    public List<PlayniteGameCacheEntry> Games { get; set; } = new();
}

public sealed class PlayniteGameCacheEntry
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<string> ProcessNames { get; set; } = new();
    public uint? SteamAppId { get; set; }
}

public sealed record PlayniteCachedGames(IReadOnlyList<PlayniteGame> Games, DateTime UpdatedUtc);

public static class PlayniteGameCacheStore
{
    public static PlayniteCachedGames? Load(string libraryPath)
    {
        try
        {
            var cachePath = AppPaths.PlayniteGamesCachePath;
            if (!File.Exists(cachePath))
            {
                return null;
            }

            var json = File.ReadAllText(cachePath);
            var cache = JsonSerializer.Deserialize(json, AppJsonContext.Default.PlayniteGameCacheFile);
            if (cache is null ||
                !string.Equals(cache.LibraryPath, libraryPath, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var games = cache.Games
                .Where(entry => entry.Id != Guid.Empty)
                .Select(entry => new PlayniteGame(
                    entry.Id,
                    string.IsNullOrWhiteSpace(entry.Name) ? entry.Id.ToString() : entry.Name,
                    entry.ProcessNames?.ToArray() ?? Array.Empty<string>(),
                    entry.SteamAppId))
                .OrderBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return new PlayniteCachedGames(games, cache.UpdatedUtc);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Failed to read the Playnite games cache: {ex.Message}");
            return null;
        }
    }

    public static void Save(string libraryPath, IReadOnlyList<PlayniteGame> games, DateTime updatedUtc)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);

            var cache = new PlayniteGameCacheFile
            {
                LibraryPath = libraryPath,
                UpdatedUtc = updatedUtc,
                Games = games
                    .Select(game => new PlayniteGameCacheEntry
                    {
                        Id = game.Id,
                        Name = game.Name,
                        ProcessNames = game.ProcessNames.ToList(),
                        SteamAppId = game.SteamAppId,
                    })
                    .ToList(),
            };

            var json = JsonSerializer.Serialize(cache, AppJsonContext.Default.PlayniteGameCacheFile);
            var cachePath = AppPaths.PlayniteGamesCachePath;
            var tempPath = cachePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, cachePath, overwrite: true);
            AppLogger.Info($"Saved Playnite games cache ({games.Count} game(s)).");
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Failed to save the Playnite games cache: {ex.Message}");
        }
    }
}
