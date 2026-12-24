using ConsoleMode.UI.Settings;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class ProfileDraftComposerTests
{
    private static AudioDeviceChoice Choice(string id, bool blacklisted) => new()
    {
        Id = id,
        Name = id,
        DisplayName = id,
        IsBlacklisted = blacklisted,
    };

    [Fact]
    public void Compose_MapsAudioTargetAndFiltersBlacklist()
    {
        var monitors = new List<MonitorConfigFile> { new() { Enabled = true } };
        var choices = new[]
        {
            Choice("A", blacklisted: true),
            Choice("B", blacklisted: true),
            Choice("b", blacklisted: true),
            Choice("C", blacklisted: false),
        };
        var target = new AudioDeviceOption
        {
            Id = "B",
            Name = "TV",
            DisplayName = "TV",
        };

        var profile = ProfileDraftComposer.Compose(" Profile ", monitors, target, choices);

        Assert.Equal(3, profile.Version);
        Assert.Equal("Profile", profile.Name);
        Assert.Same(monitors, profile.Monitors);
        Assert.NotNull(profile.AudioDevice);
        Assert.Equal("B", profile.AudioDevice!.Id);
        Assert.Equal("TV", profile.AudioDevice.Name);
        var blacklisted = Assert.Single(profile.AudioBlacklist);
        Assert.Equal("A", blacklisted.Id);
        Assert.NotEqual(default, profile.CreatedUtc);
    }

    [Fact]
    public void Compose_ClearsAudioAndBlacklistWhenNoTarget()
    {
        var withNull = ProfileDraftComposer.Compose(
            "Name",
            new List<MonitorConfigFile>(),
            null,
            [Choice("A", blacklisted: true)]);
        Assert.Null(withNull.AudioDevice);
        Assert.Empty(withNull.AudioBlacklist);

        var noAudio = new AudioDeviceOption
        {
            Id = AudioOptionBuilder.NoAudioDeviceId,
            Name = string.Empty,
            DisplayName = "Do not change",
        };
        var withNoAudio = ProfileDraftComposer.Compose(
            "Name",
            new List<MonitorConfigFile>(),
            noAudio,
            [Choice("A", blacklisted: true)]);
        Assert.Null(withNoAudio.AudioDevice);
        Assert.Empty(withNoAudio.AudioBlacklist);
    }
}
