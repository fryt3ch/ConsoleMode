namespace ConsoleMode.Features.Launchers.Playnite;

public sealed class PlayniteGameCacheEntry
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<string> ProcessNames { get; set; } = new();
    public uint? SteamAppId { get; set; }
}
