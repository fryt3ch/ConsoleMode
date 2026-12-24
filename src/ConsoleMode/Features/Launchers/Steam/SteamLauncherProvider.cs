using ConsoleMode.Infrastructure;

namespace ConsoleMode.Features.Launchers.Steam;

public sealed class SteamLauncherProvider : ILauncherProvider
{
    private readonly SteamGameScanner _scanner;
    private CancellationTokenSource? _hideCts;

    public SteamLauncherProvider(SteamGameScanner scanner)
    {
        _scanner = scanner;
    }

    public string Id => LauncherIds.Steam;
    public string DisplayName => "Steam";

    public bool RequiresFrontend(AppSettings settings) => settings.RequireSteam;

    public bool IsRunning(AppSettings settings) => ProcessProbe.IsSteamRunning();

    public bool IsConsoleFrontendRunning(AppSettings settings) => ProcessProbe.IsSteamBigPictureRunning();

    public TimeSpan FrontendStartupGrace => TimeSpan.Zero;

    public TimeSpan FrontendCloseGrace => TimeSpan.Zero;

    public void EnterConsoleMode(AppSettings settings)
    {
        SteamLauncher.OpenBigPicture();
    }

    public void ExitConsoleMode(AppSettings settings)
    {
        if (ProcessProbe.IsSteamBigPictureRunning())
        {
            AppLogger.Info("Closing Steam Big Picture...");
            SteamLauncher.CloseBigPicture();
        }

        if (settings.HideSteamOnDesktopExit)
        {
            CancelPending();
            _hideCts = new CancellationTokenSource();
            _ = SteamWindowService.HideMainWindowWhenReadyAsync(
                TimeSpan.FromSeconds(6),
                _hideCts.Token);
        }
        else
        {
            CancelPending();
        }
    }

    public void CancelPending()
    {
        _hideCts?.Cancel();
        _hideCts?.Dispose();
        _hideCts = null;
    }

    public LauncherScanResult ScanGames(AppSettings settings)
    {
        var games = _scanner.ScanCached()
            .Select(game => new LauncherGame(game.RuleKey, game.DisplayName, game.Source))
            .ToArray();

        return new LauncherScanResult(games, LauncherScanStatus.Live, DateTime.UtcNow);
    }

    public string? GetRunningGameKey(AppSettings settings)
    {
        var appId = _scanner.GetRunningAppId();
        return appId == 0 ? null : $"appid:{appId}";
    }

    public bool TryGetGameName(string key, AppSettings settings, out string name)
    {
        name = string.Empty;

        if (!key.StartsWith("appid:", StringComparison.OrdinalIgnoreCase) ||
            !ulong.TryParse(key["appid:".Length..], out var appId))
        {
            return false;
        }

        if (!_scanner.TryGetCachedGame(appId, out var game))
        {
            return false;
        }

        name = $"{game.Name} ({appId})";
        return true;
    }
}
