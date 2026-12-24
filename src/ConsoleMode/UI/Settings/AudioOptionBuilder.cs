using ConsoleMode.Localization;

namespace ConsoleMode.UI.Settings;

internal sealed record AudioOptionBuildResult(
    List<AudioDeviceOption> Options,
    List<AudioDeviceChoice> Choices,
    HashSet<string> BlacklistedIds);

internal static class AudioOptionBuilder
{
    public const string NoAudioDeviceId = "";

    public static AudioOptionBuildResult Build(
        IReadOnlyList<AudioDeviceInfo> devices,
        string? targetId,
        IReadOnlyList<AudioEndpointRef>? blacklist,
        string? targetNameFallback = null)
    {
        var knownIds = new HashSet<string>(
            devices.Select(device => device.Id),
            StringComparer.OrdinalIgnoreCase);

        var blockedIds = new HashSet<string>(
            blacklist?.Select(device => device.Id) ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);

        var options = new List<AudioDeviceOption>
        {
            new()
            {
                Id = NoAudioDeviceId,
                Name = string.Empty,
                DisplayName = Localizer.Get("AudioDoNotChange"),
            },
        };

        foreach (var device in devices)
        {
            options.Add(new AudioDeviceOption
            {
                Id = device.Id,
                Name = device.Name,
                DisplayName = FormatAudioDeviceName(device.Name, device.State),
                IsAvailable = device.State == AudioDeviceState.Active,
            });
        }

        if (!string.IsNullOrWhiteSpace(targetId) && !knownIds.Contains(targetId))
        {
            var name = string.IsNullOrWhiteSpace(targetNameFallback) ? targetId : targetNameFallback;
            options.Add(new AudioDeviceOption
            {
                Id = targetId,
                Name = name,
                DisplayName = FormatAudioUnavailable(name),
                IsAvailable = false,
            });
        }

        var choices = devices
            .Select(device => new AudioDeviceChoice
            {
                Id = device.Id,
                Name = device.Name,
                DisplayName = FormatAudioDeviceName(device.Name, device.State),
                IsAvailable = device.State == AudioDeviceState.Active,
            })
            .ToList();

        if (blacklist is not null)
        {
            foreach (var device in blacklist)
            {
                if (string.IsNullOrWhiteSpace(device.Id) || knownIds.Contains(device.Id))
                {
                    continue;
                }

                choices.Add(new AudioDeviceChoice
                {
                    Id = device.Id,
                    Name = device.Name,
                    DisplayName = FormatAudioUnavailable(
                        string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name),
                    IsAvailable = false,
                });
            }
        }

        foreach (var choice in choices)
        {
            choice.IsBlacklisted = blockedIds.Contains(choice.Id);
        }

        return new AudioOptionBuildResult(options, choices, blockedIds);
    }

    public static string FormatAudioDeviceName(string name, AudioDeviceState state)
    {
        var display = string.IsNullOrWhiteSpace(name) ? Localizer.Get("AudioDeviceFallback") : name;

        if (state == AudioDeviceState.Active)
        {
            return display;
        }

        var key = state switch
        {
            AudioDeviceState.Disabled => "AudioStateDisabled",
            AudioDeviceState.Unplugged => "AudioStateUnplugged",
            _ => "AudioStateNotPresent",
        };

        return $"{display} ({Localizer.Get(key)})";
    }

    public static string FormatAudioUnavailable(string name) =>
        $"{name} ({Localizer.Get("AudioStateNotPresent")})";
}
