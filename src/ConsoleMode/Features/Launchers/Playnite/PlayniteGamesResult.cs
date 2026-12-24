namespace ConsoleMode.Features.Launchers.Playnite;

public sealed record PlayniteGamesResult(
    IReadOnlyList<PlayniteGame> Games,
    LauncherScanStatus Status,
    DateTime? UpdatedUtc = null);
