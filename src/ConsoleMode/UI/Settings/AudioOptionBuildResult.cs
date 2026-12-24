namespace ConsoleMode.UI.Settings;

internal sealed record AudioOptionBuildResult(
    List<AudioDeviceOption> Options,
    List<AudioDeviceChoice> Choices,
    HashSet<string> BlacklistedIds);
