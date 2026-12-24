namespace ConsoleMode.Features.Launchers;

public sealed record LauncherScanResult(
    IReadOnlyList<LauncherGame> Games,
    LauncherScanStatus Status,
    DateTime? UpdatedUtc = null);
