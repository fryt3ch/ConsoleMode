using LiteDB;

namespace ConsoleMode.Features.Launchers.Playnite;

internal static class PlayniteGameReader
{
    private static readonly Guid SteamPluginId = new("cb91dfc9-b977-43bf-8e70-55f46e410fab");
    private static readonly string[] ActionTypeNames = ["File", "URL", "Emulator", "Script"];
    private static readonly string[] TrackingModeNames =
    [
        "Default",
        "Process",
        "Directory",
        "OriginalProcess",
        "ProcessName",
    ];

    public static List<PlayniteGame> ReadGames(string dbPath)
    {
        var tempPath = Path.Combine(
            Path.GetTempPath(),
            $"ConsoleMode-playnite-{Guid.NewGuid():N}.db");

        try
        {
            CopyDatabase(dbPath, tempPath);

            using var db = new LiteDatabase(new ConnectionString
            {
                Filename = tempPath,
                Upgrade = true,
            });

            var collections = new List<string>();

            foreach (var name in db.GetCollectionNames())
            {
                if (name.Equals("Game", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Games", StringComparison.OrdinalIgnoreCase))
                {
                    collections.Add(name);
                }
            }

            if (collections.Count == 0)
            {
                collections.AddRange(db.GetCollectionNames());
            }

            var games = new List<PlayniteGame>();
            var seenIds = new HashSet<Guid>();

            foreach (var collectionName in collections)
            {
                foreach (var document in db.GetCollection(collectionName).FindAll())
                {
                    var game = ParseGame(document);
                    if (game is not null && seenIds.Add(game.Id))
                    {
                        games.Add(game);
                    }
                }
            }

            return games
                .OrderBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        finally
        {
            TryDeleteFamily(tempPath);
        }
    }

    private static void CopyDatabase(string sourcePath, string targetPath)
    {
        using var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var target = new FileStream(
            targetPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None);
        source.CopyTo(target);
    }

    private static PlayniteGame? ParseGame(BsonDocument document)
    {
        var id = GetGuid(document, "_id") ?? GetGuid(document, "Id") ?? Guid.Empty;
        if (id == Guid.Empty)
        {
            return null;
        }

        if (!GetBool(document, "IsInstalled", false))
        {
            return null;
        }

        var name = GetString(document, "Name");
        if (string.IsNullOrWhiteSpace(name))
        {
            name = id.ToString();
        }

        var installDirectory = GetString(document, "InstallDirectory");
        var processNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        uint? steamAppId = null;

        var pluginId = GetGuid(document, "PluginId");
        var gameId = GetString(document, "GameId");
        if (pluginId == SteamPluginId &&
            !string.IsNullOrWhiteSpace(gameId) &&
            uint.TryParse(gameId.Trim(), out var librarySteamAppId) &&
            librarySteamAppId > 0)
        {
            steamAppId = librarySteamAppId;
        }

        if (document.RawValue.TryGetValue("GameActions", out var actionsValue) &&
            actionsValue is not null &&
            actionsValue.IsArray)
        {
            foreach (var actionValue in actionsValue.AsArray)
            {
                if (actionValue is null || !actionValue.IsDocument)
                {
                    continue;
                }

                var action = actionValue.AsDocument;
                var type = GetEnumInt(action, "Type", 0, ActionTypeNames);
                var actionPath = GetString(action, "Path");
                var trackingPath = GetString(action, "TrackingPath");
                var trackingMode = GetEnumInt(action, "TrackingMode", 0, TrackingModeNames);

                if (type == 0)
                {
                    var expandedPath = ExpandPath(actionPath, installDirectory);
                    AddProcessName(processNames, expandedPath);
                }
                else if (type == 1 && !string.IsNullOrWhiteSpace(actionPath))
                {
                    steamAppId ??= TryParseSteamAppId(actionPath);
                }

                if (trackingMode == 4 && !string.IsNullOrWhiteSpace(trackingPath))
                {
                    AddProcessName(processNames, ExpandPath(trackingPath, installDirectory));
                }
            }
        }

        return new PlayniteGame(id, name.Trim(), processNames.ToArray(), steamAppId);
    }

    private static string? ExpandPath(string? path, string? installDirectory)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var expanded = path.Trim().Trim('"');
        if (!string.IsNullOrWhiteSpace(installDirectory))
        {
            expanded = expanded.Replace("{InstallDir}", installDirectory, StringComparison.OrdinalIgnoreCase);
        }

        try
        {
            return Environment.ExpandEnvironmentVariables(expanded);
        }
        catch
        {
            return expanded;
        }
    }

    private static void AddProcessName(HashSet<string> processNames, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var trimmed = path.Trim().Trim('"');
        if (trimmed.Length == 0 ||
            trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("://", StringComparison.Ordinal))
        {
            return;
        }

        string name;
        if (trimmed.IndexOf('\\') >= 0 || trimmed.IndexOf('/') >= 0)
        {
            try
            {
                name = Path.GetFileNameWithoutExtension(trimmed);
            }
            catch
            {
                return;
            }
        }
        else
        {
            name = Path.GetFileNameWithoutExtension(trimmed);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var extension = Path.GetExtension(trimmed);
        if (!string.IsNullOrEmpty(extension) &&
            !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        name = name.Trim();
        if (name.Length == 0 ||
            name.Equals("Playnite", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Playnite.FullscreenApp", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Playnite.DesktopApp", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        processNames.Add(name);
    }

    private static uint? TryParseSteamAppId(string url)
    {
        const string marker = "steam://rungameid/";
        var index = url.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return null;
        }

        var start = index + marker.Length;
        var end = start;
        while (end < url.Length && char.IsDigit(url[end]))
        {
            end++;
        }

        return end > start && uint.TryParse(url[start..end], out var appId) && appId > 0
            ? appId
            : null;
    }

    private static Guid? GetGuid(BsonDocument document, string key)
    {
        if (!document.RawValue.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        if (value.IsGuid)
        {
            return value.AsGuid;
        }

        if (value.IsString && Guid.TryParse(value.AsString, out var parsed))
        {
            return parsed;
        }

        if (value.IsBinary && value.AsBinary?.Length == 16)
        {
            return new Guid(value.AsBinary);
        }

        return null;
    }

    private static string? GetString(BsonDocument document, string key)
    {
        if (!document.RawValue.TryGetValue(key, out var value) || value is null || value.IsNull)
        {
            return null;
        }

        return value.AsString;
    }

    private static int GetEnumInt(BsonDocument document, string key, int fallback, string[] names)
    {
        if (!document.RawValue.TryGetValue(key, out var value) || value is null || value.IsNull)
        {
            return fallback;
        }

        if (value.IsNumber)
        {
            return value.AsInt32;
        }

        if (!value.IsString)
        {
            return fallback;
        }

        var text = value.AsString;
        if (int.TryParse(text, out var parsed))
        {
            return parsed;
        }

        for (var i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], text, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return fallback;
    }

    private static bool GetBool(BsonDocument document, string key, bool fallback)
    {
        if (!document.RawValue.TryGetValue(key, out var value) || value is null || value.IsNull)
        {
            return fallback;
        }

        if (value.IsBoolean)
        {
            return value.AsBoolean;
        }

        if (value.IsNumber)
        {
            return value.AsInt32 != 0;
        }

        return value.IsString && bool.TryParse(value.AsString, out var parsed) ? parsed : fallback;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // ignore
        }
    }

    private static void TryDeleteFamily(string path)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            var stem = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(stem) || !Directory.Exists(directory))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(directory, stem + "*"))
            {
                TryDelete(file);
            }
        }
        catch
        {
            // ignore
        }
    }
}
