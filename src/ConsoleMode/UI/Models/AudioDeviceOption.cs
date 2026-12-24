namespace ConsoleMode.UI.Models;

public sealed class AudioDeviceOption
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string DisplayName { get; init; }
    public bool IsAvailable { get; init; } = true;

    public override string ToString() => DisplayName;
}
