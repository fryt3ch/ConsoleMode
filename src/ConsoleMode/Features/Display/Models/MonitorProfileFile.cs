namespace ConsoleMode.Features.Display.Models;

public sealed class MonitorProfileFile
{
    public int Version { get; set; } = 3;
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public List<MonitorConfigFile> Monitors { get; set; } = new();

    public AudioEndpointRef? AudioDevice { get; set; }
    public List<AudioEndpointRef> AudioBlacklist { get; set; } = new();

    public MonitorProfileFile Clone() => new()
    {
        Version = Version,
        Name = Name,
        CreatedUtc = CreatedUtc,
        Monitors = (Monitors ?? new List<MonitorConfigFile>())
            .Select(monitor => monitor.Clone())
            .ToList(),
        AudioDevice = AudioDevice is null
            ? null
            : new AudioEndpointRef { Id = AudioDevice.Id, Name = AudioDevice.Name },
        AudioBlacklist = (AudioBlacklist ?? new List<AudioEndpointRef>())
            .Select(device => new AudioEndpointRef { Id = device.Id, Name = device.Name })
            .ToList(),
    };
}
