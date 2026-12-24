namespace ConsoleMode.Features.Display.Models;

internal sealed class LegacyMonitorProfileFile
{
    public int Version { get; set; } = 2;
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DisplayMonitorModel Monitor { get; set; } = new();
    public uint Width { get; set; }
    public uint Height { get; set; }
    public uint RefreshHz { get; set; }
    public bool? HdrEnabled { get; set; }
    public AudioEndpointRef? AudioDevice { get; set; }
    public List<AudioEndpointRef> AudioBlacklist { get; set; } = new();
}
