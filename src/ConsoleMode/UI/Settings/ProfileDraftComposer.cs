namespace ConsoleMode.UI.Settings;

internal static class ProfileDraftComposer
{
    public static MonitorProfileFile Compose(
        string name,
        List<MonitorConfigFile> monitors,
        AudioDeviceOption? audioTarget,
        IReadOnlyList<AudioDeviceChoice> audioChoices)
    {
        var profile = new MonitorProfileFile
        {
            Version = 3,
            Name = name.Trim(),
            Monitors = monitors,
        };

        if (audioTarget is null ||
            string.Equals(audioTarget.Id, AudioOptionBuilder.NoAudioDeviceId, StringComparison.Ordinal))
        {
            profile.AudioDevice = null;
        }
        else
        {
            profile.AudioDevice = new AudioEndpointRef
            {
                Id = audioTarget.Id,
                Name = audioTarget.Name,
            };
        }

        var audioDeviceId = profile.AudioDevice?.Id;
        profile.AudioBlacklist = string.IsNullOrWhiteSpace(audioDeviceId)
            ? new List<AudioEndpointRef>()
            : audioChoices
                .Where(choice => choice.IsBlacklisted &&
                                 !string.Equals(choice.Id, audioDeviceId, StringComparison.OrdinalIgnoreCase))
                .Select(choice => new AudioEndpointRef { Id = choice.Id, Name = choice.Name })
                .ToList();

        profile.CreatedUtc = DateTime.UtcNow;
        return profile;
    }
}
