using ConsoleMode.Features.Launchers.Playnite;
using ConsoleMode.Features.Launchers.Steam;

namespace ConsoleMode.Features.Launchers;

public sealed record LauncherGame(string Key, string Name, string Source)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Key : Name;
}

public enum LauncherScanStatus
{
    Live,
    Cached,
    Locked,
    Unavailable,
}

public sealed record LauncherScanResult(
    IReadOnlyList<LauncherGame> Games,
    LauncherScanStatus Status,
    DateTime? UpdatedUtc = null);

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

public static class LauncherIds
{
    public const string Steam = "steam";
    public const string Playnite = "playnite";
}

public sealed class LauncherRegistry
{
    private readonly SteamGameScanner _steam;
    private readonly PlayniteGameScanner _playnite;
    private readonly ILauncherProvider[] _providers;

    public LauncherRegistry(SteamGameScanner steam, PlayniteGameScanner playnite)
    {
        _steam = steam;
        _playnite = playnite;
        _providers =
        [
            new SteamLauncherProvider(steam),
            new PlayniteLauncherProvider(playnite, steam),
        ];

        _steam.SnapshotChanged += OnSnapshotChanged;
        _playnite.SnapshotChanged += OnSnapshotChanged;
    }

    public event Action? SnapshotChanged;

    public IReadOnlyList<ILauncherProvider> All => _providers;

    internal SteamGameScanner Steam => _steam;
    internal PlayniteGameScanner Playnite => _playnite;

    public static string Normalize(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return LauncherIds.Steam;
        }

        var trimmed = id.Trim();
        if (string.Equals(trimmed, LauncherIds.Playnite, StringComparison.OrdinalIgnoreCase))
        {
            return LauncherIds.Playnite;
        }

        return LauncherIds.Steam;
    }

    public ILauncherProvider Get(string? id)
    {
        var normalized = Normalize(id);
        return _providers.First(provider =>
            string.Equals(provider.Id, normalized, StringComparison.OrdinalIgnoreCase));
    }

    private void OnSnapshotChanged()
    {
        try
        {
            SnapshotChanged?.Invoke();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Launcher snapshot notification failed", ex);
        }
    }
}
