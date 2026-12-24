namespace ConsoleMode.Features.Launchers.Playnite;

public sealed record PlayniteGame(
    Guid Id,
    string Name,
    IReadOnlyList<string> ProcessNames,
    uint? SteamAppId)
{
    public string RuleKey => $"playnite:{Id}";
}

public sealed record PlayniteGamesResult(
    IReadOnlyList<PlayniteGame> Games,
    LauncherScanStatus Status,
    DateTime? UpdatedUtc = null);

public sealed class PlayniteGameScanner
{
    private readonly object _scanLock = new();

    private string? _cachedPath;
    private DateTime _cachedMtimeUtc;
    private long _cachedLength = -1;
    private IReadOnlyList<PlayniteGame> _cachedGames = Array.Empty<PlayniteGame>();
    private DateTime _cachedUpdatedUtc;
    private string? _lastResultPath;
    private DateTime _lastCheckUtc = DateTime.MinValue;
    private PlayniteGamesResult _lastResult = new(Array.Empty<PlayniteGame>(), LauncherScanStatus.Unavailable);
    private bool _lockLogged;
    private IReadOnlyDictionary<Guid, PlayniteGame>? _cachedLookup;
    private long _lastBackgroundRequestTick;

    public event Action? SnapshotChanged;

    public IReadOnlyDictionary<Guid, PlayniteGame>? GetCachedLookup()
    {
        return Volatile.Read(ref _cachedLookup);
    }

    public void RequestBackgroundRefresh(AppSettings settings)
    {
        var now = Environment.TickCount64;
        var previous = Interlocked.Read(ref _lastBackgroundRequestTick);

        if (previous != 0 && now - previous < (long)TimeSpan.FromMinutes(10).TotalMilliseconds)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _lastBackgroundRequestTick, now, previous) != previous)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                ScanLibrary(settings);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to refresh the Playnite library in background", ex);
            }
        });
    }

    public bool TryGetCachedGame(Guid id, out PlayniteGame game)
    {
        var lookup = Volatile.Read(ref _cachedLookup);
        if (lookup is not null && lookup.TryGetValue(id, out game!))
        {
            return true;
        }

        game = null!;
        return false;
    }

    public PlayniteGamesResult ScanLibrary(AppSettings settings)
    {
        var path = PlayniteLocator.GetLibraryDatabasePath(settings);
        if (string.IsNullOrWhiteSpace(path))
        {
            lock (_scanLock)
            {
                _lastResultPath = null;
                _lastResult = new PlayniteGamesResult(Array.Empty<PlayniteGame>(), LauncherScanStatus.Unavailable);
                ClearLookup();
                return _lastResult;
            }
        }

        lock (_scanLock)
        {
            var now = DateTime.UtcNow;
            if (now - _lastCheckUtc < TimeSpan.FromSeconds(2) &&
                string.Equals(_lastResultPath, path, StringComparison.OrdinalIgnoreCase))
            {
                return _lastResult;
            }

            _lastCheckUtc = now;
            _lastResultPath = path;

            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    _lastResult = new PlayniteGamesResult(Array.Empty<PlayniteGame>(), LauncherScanStatus.Unavailable);
                    ClearLookup();
                    return _lastResult;
                }

                if (string.Equals(_cachedPath, path, StringComparison.OrdinalIgnoreCase) &&
                    _cachedMtimeUtc == info.LastWriteTimeUtc &&
                    _cachedLength == info.Length)
                {
                    if (Volatile.Read(ref _cachedLookup) is null)
                    {
                        PublishLookup(_cachedGames);
                    }

                    _lastResult = new PlayniteGamesResult(_cachedGames, LauncherScanStatus.Live, _cachedUpdatedUtc);
                    return _lastResult;
                }

                var games = PlayniteGameReader.ReadGames(path);
                var updated = DateTime.UtcNow;
                _cachedPath = path;
                _cachedMtimeUtc = info.LastWriteTimeUtc;
                _cachedLength = info.Length;
                _cachedGames = games;
                _cachedUpdatedUtc = updated;
                _lockLogged = false;
                PublishLookup(games);
                PlayniteGameCacheStore.Save(path, games, updated);
                AppLogger.Info($"Loaded {games.Count} installed Playnite game(s) from '{path}'.");
                _lastResult = new PlayniteGamesResult(games, LauncherScanStatus.Live, updated);
                return _lastResult;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!_lockLogged)
                {
                    _lockLogged = true;
                    AppLogger.Info("Playnite library is locked by Playnite; using the cached game list when available.");
                }

                return UseFallback(path, LauncherScanStatus.Locked);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to read the Playnite library", ex);
                return UseFallback(path, LauncherScanStatus.Unavailable);
            }
        }
    }

    private PlayniteGamesResult UseFallback(string path, LauncherScanStatus fallbackStatus)
    {
        var cached = PlayniteGameCacheStore.Load(path);
        if (cached is not null)
        {
            _lastResult = new PlayniteGamesResult(cached.Games, LauncherScanStatus.Cached, cached.UpdatedUtc);
            PublishLookup(cached.Games);
            return _lastResult;
        }

        _lastResult = new PlayniteGamesResult(Array.Empty<PlayniteGame>(), fallbackStatus);
        ClearLookup();
        return _lastResult;
    }

    private void ClearLookup()
    {
        Volatile.Write(ref _cachedLookup, null);
        NotifySnapshotChanged();
    }

    private void PublishLookup(IReadOnlyList<PlayniteGame> games)
    {
        var lookup = new Dictionary<Guid, PlayniteGame>(games.Count);
        foreach (var game in games)
        {
            lookup[game.Id] = game;
        }

        Volatile.Write(ref _cachedLookup, lookup);
        NotifySnapshotChanged();
    }

    private void NotifySnapshotChanged()
    {
        try
        {
            SnapshotChanged?.Invoke();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Playnite snapshot notification failed", ex);
        }
    }
}
