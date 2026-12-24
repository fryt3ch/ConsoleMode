namespace ConsoleModeSwitcher.Services;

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
    void ApplyStartupState(AppSettings settings);
    LauncherScanResult ScanGames(AppSettings settings);
    string? GetRunningGameKey(AppSettings settings);
    bool TryGetGameName(string key, AppSettings settings, out string name);
}

public static class LauncherIds
{
    public const string Steam = "steam";
    public const string Playnite = "playnite";
}

public static class LauncherRegistry
{
    private static readonly ILauncherProvider[] Providers =
    [
        new SteamLauncherProvider(),
        new PlayniteLauncherProvider(),
    ];

    public static IReadOnlyList<ILauncherProvider> All => Providers;

    public static IReadOnlyList<string> KnownIds => Providers.Select(provider => provider.Id).ToArray();

    public static string Normalize(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return LauncherIds.Steam;
        }

        var trimmed = id.Trim();
        var match = Providers.FirstOrDefault(provider =>
            string.Equals(provider.Id, trimmed, StringComparison.OrdinalIgnoreCase));

        return match?.Id ?? LauncherIds.Steam;
    }

    public static ILauncherProvider Get(string? id)
    {
        var normalized = Normalize(id);
        return Providers.First(provider =>
            string.Equals(provider.Id, normalized, StringComparison.OrdinalIgnoreCase));
    }
}
