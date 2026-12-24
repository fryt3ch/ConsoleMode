namespace ConsoleMode.Features.Audio;

public sealed class AudioDeviceInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public AudioDeviceState State { get; init; }
    public bool IsDefault { get; init; }
}
