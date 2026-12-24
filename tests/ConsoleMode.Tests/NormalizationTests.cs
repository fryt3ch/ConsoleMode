using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Services;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class NormalizationTests
{
    [Fact]
    public void SettingsNormalizer_AppliesDefaultsAndNormalizesFields()
    {
        var settings = new AppSettings
        {
            Language = " RU ",
            Theme = " DARK ",
            Launcher = "Playnite",
            ConsoleMode = "  abc  ",
            DesktopMode = " ",
            PlaynitePath = " C:\\Playnite ",
            PlayniteExitBehavior = " DESKTOP ",
            GameProfiles = new Dictionary<string, string>
            {
                [" appid:1 "] = " prof ",
                ["  "] = "ignored",
                ["other"] = " ",
            },
            GracePeriodSeconds = -5,
            WinHoldSeconds = 0,
            TVStartupSeconds = -1,
            HAServer = "http://homeassistant.local:8123///",
            TVEntity = " ",
            TVSource = null!,
            TVHdmiUri = null!,
            HAToken = null!,
        };

        SettingsNormalizer.Normalize(settings);

        Assert.Equal("ru", settings.Language);
        Assert.Equal("dark", settings.Theme);
        Assert.Equal(LauncherIds.Playnite, settings.Launcher);
        Assert.Equal("abc", settings.ConsoleMode);
        Assert.Equal("Desktop", settings.DesktopMode);
        Assert.Equal("C:\\Playnite", settings.PlaynitePath);
        Assert.Equal(PlayniteExitModes.Desktop, settings.PlayniteExitBehavior);
        Assert.Single(settings.GameProfiles);
        Assert.True(settings.GameProfiles.TryGetValue("APPID:1", out var profile));
        Assert.Equal("prof", profile);
        Assert.Equal(0, settings.GracePeriodSeconds);
        Assert.Equal(1, settings.WinHoldSeconds);
        Assert.Equal(0, settings.TVStartupSeconds);
        Assert.Equal("http://homeassistant.local:8123", settings.HAServer);
        Assert.Equal("media_player.tv", settings.TVEntity);
        Assert.Equal(string.Empty, settings.TVSource);
        Assert.Equal(string.Empty, settings.TVHdmiUri);
        Assert.Equal(string.Empty, settings.HAToken);
    }

    [Fact]
    public void SettingsNormalizer_UsesDefaultServerWhenBlank()
    {
        var settings = new AppSettings { HAServer = " " };

        SettingsNormalizer.Normalize(settings);

        Assert.Equal("http://homeassistant.local:8123", settings.HAServer);
    }

    [Fact]
    public void ProfileNameRules_TrimsValidName()
    {
        Assert.True(ProfileNameRules.TryNormalize("  Living Room  ", out var name, out var error));

        Assert.Equal("Living Room", name);
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null, "ProfileNameRequired")]
    [InlineData("", "ProfileNameRequired")]
    [InlineData("   ", "ProfileNameRequired")]
    [InlineData(".", "ProfileNameInvalid")]
    [InlineData("..", "ProfileNameInvalid")]
    [InlineData("bad.", "ProfileNameInvalid")]
    [InlineData("bad\u0001name", "ProfileNameInvalid")]
    public void ProfileNameRules_RejectsInvalidNames(string? rawName, string expectedError)
    {
        Assert.False(ProfileNameRules.TryNormalize(rawName, out _, out var error));
        Assert.Equal(expectedError, error);
    }

    [Fact]
    public void ProfileNameRules_RejectsNamesOver100Characters()
    {
        var valid = new string('a', 100);
        var invalid = new string('a', 101);

        Assert.True(ProfileNameRules.TryNormalize(valid, out _, out _));
        Assert.False(ProfileNameRules.TryNormalize(invalid, out _, out var error));
        Assert.Equal("ProfileNameInvalid", error);
    }

    [Fact]
    public void MonitorProfileNormalizer_ReanchorsAroundChosenPrimary()
    {
        var profile = new MonitorProfileFile
        {
            Monitors =
            [
                new MonitorConfigFile { Primary = true, Enabled = true, X = 100, Y = 50, Width = 1920, Height = 1080 },
                new MonitorConfigFile { Primary = true, Enabled = true, X = 300, Y = 100, Width = 1920, Height = 1080 },
                new MonitorConfigFile { Enabled = false, X = 500, Y = 200, Width = 1280, Height = 720 },
            ],
        };

        MonitorProfileNormalizer.Normalize(profile);

        Assert.Equal(0, profile.Monitors[0].X);
        Assert.Equal(0, profile.Monitors[0].Y);
        Assert.True(profile.Monitors[0].Primary);
        Assert.Equal(200, profile.Monitors[1].X);
        Assert.Equal(50, profile.Monitors[1].Y);
        Assert.False(profile.Monitors[1].Primary);
        Assert.Equal(400, profile.Monitors[2].X);
        Assert.Equal(150, profile.Monitors[2].Y);
        Assert.False(profile.Monitors[2].Primary);
    }

    [Fact]
    public void MonitorProfileNormalizer_UsesFirstEnabledWhenNoPrimaryFlagged()
    {
        var profile = new MonitorProfileFile
        {
            Monitors =
            [
                new MonitorConfigFile { Enabled = false, X = 10, Y = 10 },
                new MonitorConfigFile { Enabled = true, X = 50, Y = 20 },
            ],
        };

        MonitorProfileNormalizer.Normalize(profile);

        Assert.False(profile.Monitors[0].Primary);
        Assert.Equal(-40, profile.Monitors[0].X);
        Assert.Equal(-10, profile.Monitors[0].Y);
        Assert.True(profile.Monitors[1].Primary);
        Assert.Equal(0, profile.Monitors[1].X);
        Assert.Equal(0, profile.Monitors[1].Y);
    }

    [Fact]
    public void MonitorProfileNormalizer_HandlesEmptyMonitorList()
    {
        var profile = new MonitorProfileFile { Monitors = null! };

        MonitorProfileNormalizer.Normalize(profile);

        Assert.NotNull(profile.Monitors);
        Assert.Empty(profile.Monitors);
    }
}
