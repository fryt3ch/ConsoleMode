namespace ConsoleMode.Features.Launchers.Playnite;

public static class PlayniteExitModes
{
    public const string Close = "close";
    public const string Desktop = "desktop";
    public const string Leave = "leave";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Desktop => Desktop,
        Leave => Leave,
        _ => Close,
    };
}
