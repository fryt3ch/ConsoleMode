using ConsoleMode.Localization;
using ConsoleMode.UI.Settings;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class SettingsValidatorTests
{
    [Fact]
    public void TryValidate_AllowsNonTvSettingsWithoutCredentials()
    {
        var settings = new AppSettings
        {
            TVControl = false,
            HAToken = string.Empty,
            HAServer = string.Empty,
        };

        Assert.True(SettingsValidator.TryValidate(settings, out var error));
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void TryValidate_RequiresTokenThenServerWhenTvEnabled()
    {
        var missingToken = new AppSettings
        {
            TVControl = true,
            HAToken = " ",
            HAServer = "http://ha",
        };
        Assert.False(SettingsValidator.TryValidate(missingToken, out var error));
        Assert.Equal(Localizer.Get("ValidationTokenRequired"), error);

        var missingServer = new AppSettings
        {
            TVControl = true,
            HAToken = "token",
            HAServer = " ",
        };
        Assert.False(SettingsValidator.TryValidate(missingServer, out error));
        Assert.Equal(Localizer.Get("ValidationServerRequired"), error);

        var valid = new AppSettings
        {
            TVControl = true,
            HAToken = "token",
            HAServer = "http://ha",
        };
        Assert.True(SettingsValidator.TryValidate(valid, out error));
        Assert.Equal(string.Empty, error);
    }
}
