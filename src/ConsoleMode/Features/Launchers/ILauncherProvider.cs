namespace ConsoleMode.Features.Launchers;

public interface ILauncherProvider
{
    string Id { get; }
    string DisplayName { get; }
    bool RequiresFrontend(AppSettings settings);
    bool IsRunning(AppSettings settings);
    bool IsConsoleFrontendRunning(AppSettings settings);
    TimeSpan FrontendStartupGrace { get; }
    TimeSpan FrontendCloseGrace { get; }
    void EnterConsoleMode(AppSettings settings);
    void ExitConsoleMode(AppSettings settings);
    void CancelPending();
    LauncherScanResult ScanGames(AppSettings settings);
    string? GetRunningGameKey(AppSettings settings);
    bool TryGetGameName(string key, AppSettings settings, out string name);
}
