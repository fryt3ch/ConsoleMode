namespace ConsoleMode.Features.Display.Models;

public sealed class DisplayProfileFile
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<DisplayPathModel> Paths { get; set; } = new();
    public List<DisplayModeModel> Modes { get; set; } = new();
}
