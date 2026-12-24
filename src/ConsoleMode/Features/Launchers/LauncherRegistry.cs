namespace ConsoleMode.Features.Launchers;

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
