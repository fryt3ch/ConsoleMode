using ConsoleMode.UI.Settings;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class AudioOptionBuilderTests
{
    private static readonly AudioDeviceInfo[] Devices =
    [
        new() { Id = "A", Name = "Speakers", State = AudioDeviceState.Active },
        new() { Id = "B", Name = "TV", State = AudioDeviceState.Unplugged },
    ];

    [Fact]
    public void Build_CreatesOptionsChoicesAndBlacklistFlags()
    {
        var result = AudioOptionBuilder.Build(
            Devices,
            targetId: "B",
            blacklist:
            [
                new AudioEndpointRef { Id = "A", Name = "Speakers" },
                new AudioEndpointRef { Id = "missing", Name = "Ghost" },
            ]);

        Assert.Equal(3, result.Options.Count);
        Assert.Equal(AudioOptionBuilder.NoAudioDeviceId, result.Options[0].Id);
        Assert.Equal("A", result.Options[1].Id);
        Assert.True(result.Options[1].IsAvailable);
        Assert.Equal("B", result.Options[2].Id);
        Assert.False(result.Options[2].IsAvailable);

        Assert.Equal(3, result.Choices.Count);
        Assert.Contains(result.Choices, choice => choice.Id == "A" && choice.IsBlacklisted);
        Assert.Contains(result.Choices, choice => choice.Id == "B" && !choice.IsBlacklisted);
        Assert.Contains(result.Choices, choice => choice.Id == "missing" && choice.IsBlacklisted);
        Assert.Contains("A", result.BlacklistedIds);
        Assert.Contains("missing", result.BlacklistedIds);
    }

    [Fact]
    public void Build_AddsUnavailableOptionForUnknownTarget()
    {
        var result = AudioOptionBuilder.Build(
            Devices,
            targetId: "Z",
            blacklist: null,
            targetNameFallback: "Old TV");

        var unknown = Assert.Single(result.Options, option => option.Id == "Z");
        Assert.Equal("Old TV", unknown.Name);
        Assert.False(unknown.IsAvailable);
        Assert.Contains("Old TV", unknown.DisplayName);
    }

    [Fact]
    public void Build_HandlesNoDevicesOrBlacklist()
    {
        var result = AudioOptionBuilder.Build(Array.Empty<AudioDeviceInfo>(), null, null);

        var option = Assert.Single(result.Options);
        Assert.Equal(AudioOptionBuilder.NoAudioDeviceId, option.Id);
        Assert.Empty(result.Choices);
        Assert.Empty(result.BlacklistedIds);
    }
}
