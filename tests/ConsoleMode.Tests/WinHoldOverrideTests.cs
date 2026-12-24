using ConsoleMode.Engine;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class WinHoldOverrideTests
{
    [Fact]
    public void Tick_StartsAndTriggersAfterHoldDuration()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var held = false;
        var overrideState = new WinHoldOverride(() => held, () => now);
        var settings = new AppSettings { WinHoldSeconds = 2 };

        Assert.False(overrideState.Tick(settings, consoleMode: false));

        held = true;
        Assert.False(overrideState.Tick(settings, consoleMode: true));

        now = now.AddSeconds(1);
        Assert.False(overrideState.Tick(settings, consoleMode: true));

        now = now.AddSeconds(1);
        Assert.True(overrideState.Tick(settings, consoleMode: true));

        Assert.False(overrideState.Tick(settings, consoleMode: true));
    }

    [Fact]
    public void Tick_ReleaseBeforeThresholdCancelsHold()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var held = true;
        var overrideState = new WinHoldOverride(() => held, () => now);
        var settings = new AppSettings { WinHoldSeconds = 2 };

        Assert.False(overrideState.Tick(settings, consoleMode: true));

        now = now.AddSeconds(1);
        held = false;
        Assert.False(overrideState.Tick(settings, consoleMode: true));

        held = true;
        Assert.False(overrideState.Tick(settings, consoleMode: true));

        now = now.AddSeconds(1);
        Assert.False(overrideState.Tick(settings, consoleMode: true));

        now = now.AddSeconds(1);
        Assert.True(overrideState.Tick(settings, consoleMode: true));
    }

    [Fact]
    public void Reset_ClearsInProgressHold()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var held = true;
        var overrideState = new WinHoldOverride(() => held, () => now);
        var settings = new AppSettings { WinHoldSeconds = 2 };

        Assert.False(overrideState.Tick(settings, consoleMode: true));
        now = now.AddSeconds(1);
        overrideState.Reset();

        now = now.AddSeconds(1);
        Assert.False(overrideState.Tick(settings, consoleMode: true));

        now = now.AddSeconds(2);
        Assert.True(overrideState.Tick(settings, consoleMode: true));
    }
}
