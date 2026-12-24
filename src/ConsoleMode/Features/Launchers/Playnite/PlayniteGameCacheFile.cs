namespace ConsoleMode.Features.Launchers.Playnite;

public sealed class PlayniteGameCacheFile
{
    public string LibraryPath { get; set; } = string.Empty;
    public DateTime UpdatedUtc { get; set; }
    public List<PlayniteGameCacheEntry> Games { get; set; } = new();
}
