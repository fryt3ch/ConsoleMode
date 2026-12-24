namespace ConsoleMode.Features.Launchers.Playnite;

public sealed record PlayniteGame(
    Guid Id,
    string Name,
    IReadOnlyList<string> ProcessNames,
    uint? SteamAppId)
{
    public string RuleKey => $"playnite:{Id}";
}
