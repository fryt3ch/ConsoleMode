namespace ConsoleMode.Features.Launchers.Steam;

public sealed record SteamGame(ulong AppId, string Name, string Source)
{
    public string RuleKey => $"appid:{AppId}";
    public string DisplayName => string.IsNullOrWhiteSpace(Name)
        ? $"appid:{AppId} [{Source}]"
        : $"{Name} ({AppId}) [{Source}]";
}
