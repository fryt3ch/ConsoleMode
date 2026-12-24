namespace ConsoleMode.Features.Audio;

[Flags]
public enum AudioDeviceState
{
    Active = 0x1,
    Disabled = 0x2,
    NotPresent = 0x4,
    Unplugged = 0x8,
}

public sealed class AudioDeviceInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public AudioDeviceState State { get; init; }
    public bool IsDefault { get; init; }
}

public sealed class AudioEndpointRef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
