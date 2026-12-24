using ConsoleMode.Engine;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class FrontendWatchdogTests
{
    private static AppSettings Settings() => new();

    [Fact]
    public void Tick_StartsAndExpiresStartupGraceWhenLauncherNotRunning()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var launcher = new TestLauncher
        {
            RequiresFrontendValue = true,
            IsRunningValue = false,
            FrontendRunningValue = false,
            FrontendStartupGrace = TimeSpan.FromSeconds(20),
        };
        var watchdog = new FrontendWatchdog(() => now);

        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
        now = now.AddSeconds(10);
        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
        now = now.AddSeconds(10);
        Assert.True(watchdog.Tick(Settings(), launcher, EngineMode.Console));
    }

    [Fact]
    public void Tick_UsesCloseGraceAfterFrontendWasSeen()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var launcher = new TestLauncher
        {
            RequiresFrontendValue = true,
            IsRunningValue = true,
            FrontendRunningValue = true,
            FrontendCloseGrace = TimeSpan.FromSeconds(3),
        };
        var watchdog = new FrontendWatchdog(() => now);

        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));

        launcher.FrontendRunningValue = false;
        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));

        now = now.AddSeconds(2);
        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));

        now = now.AddSeconds(1);
        Assert.True(watchdog.Tick(Settings(), launcher, EngineMode.Console));
    }

    [Fact]
    public void Tick_IgnoresWhenNotRequiredOrNotInConsoleMode()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var watcher = new FrontendWatchdog(() => now);

        Assert.False(watcher.Tick(
            Settings(),
            new TestLauncher { RequiresFrontendValue = false, FrontendRunningValue = false },
            EngineMode.Console));

        Assert.False(watcher.Tick(
            Settings(),
            new TestLauncher { RequiresFrontendValue = true, FrontendRunningValue = false },
            EngineMode.Desktop));
    }

    [Fact]
    public void Tick_DoesNothingWhileLauncherRunningAndFrontendNeverSeen()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var launcher = new TestLauncher
        {
            RequiresFrontendValue = true,
            IsRunningValue = true,
            FrontendRunningValue = false,
            FrontendStartupGrace = TimeSpan.FromSeconds(20),
        };
        var watchdog = new FrontendWatchdog(() => now);

        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
        now = now.AddSeconds(30);
        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
    }

    [Fact]
    public void Reset_ClearsSeenState()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0);
        var launcher = new TestLauncher
        {
            RequiresFrontendValue = true,
            IsRunningValue = true,
            FrontendRunningValue = true,
            FrontendStartupGrace = TimeSpan.FromSeconds(20),
            FrontendCloseGrace = TimeSpan.FromSeconds(3),
        };
        var watchdog = new FrontendWatchdog(() => now);

        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
        watchdog.Reset();

        launcher.FrontendRunningValue = false;
        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
        now = now.AddSeconds(30);
        Assert.False(watchdog.Tick(Settings(), launcher, EngineMode.Console));
    }

    private sealed class TestLauncher : ILauncherProvider
    {
        public bool RequiresFrontendValue { get; set; } = true;
        public bool IsRunningValue { get; set; }
        public bool FrontendRunningValue { get; set; }

        public string Id => "test";
        public string DisplayName => "Test Launcher";
        public TimeSpan FrontendStartupGrace { get; set; } = TimeSpan.FromSeconds(20);
        public TimeSpan FrontendCloseGrace { get; set; } = TimeSpan.FromSeconds(3);

        public bool RequiresFrontend(AppSettings settings) => RequiresFrontendValue;
        public bool IsRunning(AppSettings settings) => IsRunningValue;
        public bool IsConsoleFrontendRunning(AppSettings settings) => FrontendRunningValue;
        public void EnterConsoleMode(AppSettings settings) { }
        public void ExitConsoleMode(AppSettings settings) { }
        public void CancelPending() { }
        public LauncherScanResult ScanGames(AppSettings settings) =>
            new(Array.Empty<LauncherGame>(), LauncherScanStatus.Live);
        public string? GetRunningGameKey(AppSettings settings) => null;

        public bool TryGetGameName(string key, AppSettings settings, out string name)
        {
            name = string.Empty;
            return false;
        }
    }
}
