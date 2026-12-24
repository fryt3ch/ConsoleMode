using ConsoleMode.Features.Launchers.Steam;

namespace ConsoleMode.Features.Launchers.Playnite;

public sealed class PlayniteLauncherProvider : ILauncherProvider
{
    private readonly PlayniteGameScanner _scanner;
    private readonly SteamGameScanner _steamScanner;
    private readonly PlayniteProcessController _processes = new();

    public PlayniteLauncherProvider(PlayniteGameScanner scanner, SteamGameScanner steamScanner)
    {
        _scanner = scanner;
        _steamScanner = steamScanner;
    }

    public string Id => LauncherIds.Playnite;
    public string DisplayName => "Playnite";

    public bool RequiresFrontend(AppSettings settings) => settings.RequirePlaynite;

    public bool IsRunning(AppSettings settings) => _processes.IsPlayniteRunning();

    public bool IsConsoleFrontendRunning(AppSettings settings) => _processes.IsFullscreenWindowRunning();

    public TimeSpan FrontendStartupGrace => TimeSpan.FromSeconds(20);

    public TimeSpan FrontendCloseGrace => TimeSpan.FromSeconds(3);

    public void EnterConsoleMode(AppSettings settings)
    {
        var exe = PlayniteLocator.GetFullscreenExe(settings);
        if (exe is null)
        {
            AppLogger.Warn("Playnite installation not found - set the Playnite path in settings.");
            return;
        }

        _processes.TryStart(exe, null, Path.GetDirectoryName(exe));
    }

    public void ExitConsoleMode(AppSettings settings)
    {
        var behavior = PlayniteExitModes.Normalize(settings.PlayniteExitBehavior);

        if (string.Equals(behavior, PlayniteExitModes.Leave, StringComparison.Ordinal))
        {
            return;
        }

        if (!_processes.IsPlayniteRunning())
        {
            AppLogger.Info("Playnite is not running - skipping exit action.");
            return;
        }

        if (string.Equals(behavior, PlayniteExitModes.Desktop, StringComparison.Ordinal))
        {
            var desktop = PlayniteLocator.GetDesktopExe(settings);
            if (desktop is null)
            {
                AppLogger.Warn("Playnite Desktop executable not found - cannot switch to Desktop Mode.");
                return;
            }

            AppLogger.Info("Switching Playnite to Desktop Mode...");
            _processes.TryStart(desktop, null, Path.GetDirectoryName(desktop));
            return;
        }

        AppLogger.Info("Closing Playnite...");
        _processes.ClosePlaynite(settings);
    }

    public void CancelPending()
    {
    }

    public LauncherScanResult ScanGames(AppSettings settings)
    {
        var result = _scanner.ScanLibrary(settings);
        var games = result.Games
            .Select(game => new LauncherGame(game.RuleKey, game.Name, "Playnite"))
            .ToArray();

        return new LauncherScanResult(games, result.Status, result.UpdatedUtc);
    }

    public string? GetRunningGameKey(AppSettings settings)
    {
        _scanner.RequestBackgroundRefresh(settings);

        var lookup = _scanner.GetCachedLookup();
        if (lookup is null || lookup.Count == 0)
        {
            return null;
        }

        var games = lookup.Values;

        var steamAppId = _steamScanner.GetRunningAppId();
        if (steamAppId > 0)
        {
            foreach (var game in games)
            {
                if (game.SteamAppId == steamAppId)
                {
                    return game.RuleKey;
                }
            }
        }

        if (!games.Any(game => game.ProcessNames.Count > 0))
        {
            return null;
        }

        var running = _processes.GetRunningProcessNames();
        if (running.Count == 0)
        {
            return null;
        }

        foreach (var game in games)
        {
            foreach (var processName in game.ProcessNames)
            {
                if (running.Contains(processName))
                {
                    return game.RuleKey;
                }
            }
        }

        return null;
    }

    public bool TryGetGameName(string key, AppSettings settings, out string name)
    {
        name = string.Empty;

        if (!key.StartsWith("playnite:", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(key["playnite:".Length..], out var id))
        {
            return false;
        }

        if (!_scanner.TryGetCachedGame(id, out var game))
        {
            return false;
        }

        name = game.Name;
        return true;
    }
}
