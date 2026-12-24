using ConsoleMode.Engine;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class RuleIndexTests
{
    [Fact]
    public void Update_NormalizesKeysAndSkipsInvalidEntries()
    {
        var index = new RuleIndex();
        index.Update(new Dictionary<string, string>
        {
            [" appid:10 "] = " profA ",
            ["  "] = "ignored",
            ["blankTarget"] = " ",
            ["EldenRing.exe"] = "profB",
            [".exe"] = "ignoredToo",
            ["Hades"] = "profC",
        });

        var launcher = index.Resolve("APPID:10", _ => false);
        Assert.NotNull(launcher);
        Assert.Equal("APPID:10", launcher.Value.Key);
        Assert.Equal("profA", launcher.Value.Profile);

        var process = index.Resolve(null, name => name == "EldenRing");
        Assert.NotNull(process);
        Assert.Equal("EldenRing", process.Value.Key);
        Assert.Equal("profB", process.Value.Profile);

        Assert.Null(index.Resolve("appid:99", name => name == "ignored" || name == "ignoredToo"));
    }

    [Fact]
    public void Resolve_PrefersLauncherRuleOverProcessRule()
    {
        var index = new RuleIndex();
        index.Update(new Dictionary<string, string>
        {
            ["appid:1"] = "launcherProfile",
            ["Game.exe"] = "processProfile",
        });

        var target = index.Resolve("appid:1", _ => true);

        Assert.NotNull(target);
        Assert.Equal("appid:1", target.Value.Key);
        Assert.Equal("launcherProfile", target.Value.Profile);
    }

    [Fact]
    public void Resolve_FallsBackToProcessRuleWhenLauncherNotConfigured()
    {
        var index = new RuleIndex();
        index.Update(new Dictionary<string, string>
        {
            ["Game.exe"] = "processProfile",
        });

        var target = index.Resolve("appid:missing", name => name == "Game");

        Assert.NotNull(target);
        Assert.Equal("Game", target.Value.Key);
        Assert.Equal("processProfile", target.Value.Profile);
    }

    [Fact]
    public void Resolve_ReturnsNullWhenNothingMatches()
    {
        var index = new RuleIndex();
        index.Update(new Dictionary<string, string>
        {
            ["appid:1"] = "launcherProfile",
            ["Game.exe"] = "processProfile",
        });

        Assert.Null(index.Resolve("appid:2", _ => false));
        Assert.Null(index.Resolve("   ", _ => false));
    }
}
