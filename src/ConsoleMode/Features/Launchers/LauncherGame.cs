namespace ConsoleMode.Features.Launchers;

public sealed record LauncherGame(string Key, string Name, string Source)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Key : Name;
}
