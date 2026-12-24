using Microsoft.Win32;

namespace ConsoleMode.Features.Launchers.Steam;

public sealed record SteamGame(ulong AppId, string Name, string Source)
{
    public string RuleKey => $"appid:{AppId}";
    public string DisplayName => string.IsNullOrWhiteSpace(Name)
        ? $"appid:{AppId} [{Source}]"
        : $"{Name} ({AppId}) [{Source}]";
}

public sealed class SteamGameScanner
{
    private readonly object _cacheLock = new();
    private readonly object _scanGate = new();
    private readonly SteamLibraryLocator _libraryLocator = new();
    private readonly SteamManifestReader _manifestReader = new();
    private readonly SteamShortcutReader _shortcutReader = new();

    private IReadOnlyDictionary<ulong, SteamGame>? _cachedLookup;
    private IReadOnlyList<SteamGame>? _lastScanResult;
    private long _lastScanTick;

    public event Action? SnapshotChanged;

    public string? GetSteamPath() => _libraryLocator.GetSteamPath();

    public IReadOnlyList<SteamGame> ScanCached(string? steamPath = null)
    {
        lock (_scanGate)
        {
            var now = Environment.TickCount64;
            if (_lastScanResult is not null && now - _lastScanTick < 5000)
            {
                return _lastScanResult;
            }

            var result = ScanCachedCore(steamPath);
            _lastScanResult = result;
            _lastScanTick = Environment.TickCount64;
            return result;
        }
    }

    private IReadOnlyList<SteamGame> ScanCachedCore(string? steamPath)
    {
        steamPath ??= GetSteamPath();
        if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
        {
            return Array.Empty<SteamGame>();
        }

        var map = new Dictionary<ulong, SteamGame>();

        lock (_cacheLock)
        {
            foreach (var game in _manifestReader.ReadInstalledApps(steamPath, _libraryLocator))
            {
                map.TryAdd(game.AppId, game);
            }
        }

        foreach (var game in _shortcutReader.ReadShortcutApps(steamPath))
        {
            map.TryAdd(game.AppId, game);
        }

        PublishLookup(map);

        return map.Values
            .OrderBy(game => game.Source, StringComparer.Ordinal)
            .ThenBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public bool TryGetCachedGame(ulong appId, out SteamGame game)
    {
        var lookup = Volatile.Read(ref _cachedLookup);
        if (lookup is not null && lookup.TryGetValue(appId, out game!))
        {
            return true;
        }

        game = null!;
        return false;
    }

    public ulong GetRunningAppId()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var raw = key?.GetValue("RunningAppID");
            return raw switch
            {
                int value => unchecked((uint)value),
                uint value => value,
                long value => unchecked((uint)value),
                ulong value => unchecked((uint)value),
                _ => 0,
            };
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to read Steam RunningAppID", ex);
            return 0;
        }
    }

    private void PublishLookup(Dictionary<ulong, SteamGame> map)
    {
        var lookup = new Dictionary<ulong, SteamGame>(map.Count);
        foreach (var pair in map)
        {
            lookup[pair.Key] = pair.Value;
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
            AppLogger.Error("Steam snapshot notification failed", ex);
        }
    }
}
