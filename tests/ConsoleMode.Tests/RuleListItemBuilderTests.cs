using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Localization;
using ConsoleMode.UI.Settings;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class RuleListItemBuilderTests
{
    [Fact]
    public void Build_NormalizesProfilesAndResolvesGameNames()
    {
        var snapshot = new ProfileSnapshot(
            new Dictionary<string, ProfileSnapshotEntry>(StringComparer.OrdinalIgnoreCase)
            {
                ["p1"] = new("p1", "Gaming", "summary-p1"),
            },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Gaming"] = "p1",
            });
        var rules = new Dictionary<string, string>
        {
            ["appid:10"] = "Gaming",
            ["EldenRing"] = "missing-profile",
        };

        var result = RuleListItemBuilder.Build(
            rules,
            snapshot,
            key => key == "appid:10" ? "Cool Game" : null);

        Assert.Equal("p1", result.NormalizedRules["appid:10"]);
        Assert.Equal("missing-profile", result.NormalizedRules["EldenRing"]);

        Assert.Equal(2, result.Items.Count);
        var game = result.Items[0];
        Assert.Equal("appid:10", game.Key);
        Assert.Equal("Cool Game", game.Game);
        Assert.Equal("Gaming", game.Profile);
        Assert.Equal("summary-p1", game.ProfileSummary);

        var process = result.Items[1];
        Assert.Equal("EldenRing", process.Key);
        Assert.Equal(Localizer.Format("ProcessSuffix", "EldenRing"), process.Game);
        Assert.Equal("missing-profile", process.Profile);
    }
}
