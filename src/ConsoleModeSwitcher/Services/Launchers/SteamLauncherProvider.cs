namespace ConsoleModeSwitcher.Services;

public sealed class SteamLauncherProvider : ILauncherProvider
{
    private CancellationTokenSource? _hideCts;

    public string Id => LauncherIds.Steam;
    public string DisplayName => "Steam";

    public bool RequiresFrontend(AppSettings settings) => settings.RequireSteam;

    public bool IsRunning(AppSettings settings) => RuntimeChecks.IsSteamRunning();

    public bool IsConsoleFrontendRunning(AppSettings settings) => RuntimeChecks.IsSteamBigPictureRunning();

    public TimeSpan FrontendStartupGrace => TimeSpan.Zero;

    public TimeSpan FrontendCloseGrace => TimeSpan.Zero;

    public void EnterConsoleMode(AppSettings settings)
    {
        SteamLauncher.OpenBigPicture();
    }

    public void ExitConsoleMode(AppSettings settings)
    {
        if (RuntimeChecks.IsSteamBigPictureRunning())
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

    public void ApplyStartupState(AppSettings settings)
    {
        SteamIntroService.ApplyStartupState(settings.DisableBigPictureIntro);
    }

    public LauncherScanResult ScanGames(AppSettings settings)
    {
        var games = SteamGameScanner.ScanCached()
            .Select(game => new LauncherGame(game.RuleKey, game.DisplayName, game.Source))
            .ToArray();

        return new LauncherScanResult(games, LauncherScanStatus.Live, DateTime.UtcNow);
    }

    public string? GetRunningGameKey(AppSettings settings)
    {
        var appId = SteamGameScanner.GetRunningAppId();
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

        var game = SteamGameScanner.ScanCached().FirstOrDefault(candidate => candidate.AppId == appId);
        if (game is null)
        {
            return false;
        }

        name = $"{game.Name} ({appId})";
        return true;
    }
}
