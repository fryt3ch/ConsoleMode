using ConsoleMode.Features.Display.Monitors;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class MonitorMatcherTests
{
    private static DisplayMonitorModel Monitor(
        string devicePath = "",
        string friendlyName = "",
        ushort manufactureId = 0,
        ushort productCodeId = 0) => new()
    {
        DevicePath = devicePath,
        FriendlyName = friendlyName,
        EdidManufactureId = manufactureId,
        EdidProductCodeId = productCodeId,
    };

    [Fact]
    public void IsSameMonitor_MatchesByDevicePathFirst()
    {
        var saved = Monitor("path-1", "Old name", 1, 2);
        var current = Monitor("PATH-1", "New name", 9, 9);

        Assert.True(MonitorMatcher.IsSameMonitor(saved, current));
    }

    [Fact]
    public void IsSameMonitor_MatchesByEdidWhenFriendlyNameCompatible()
    {
        var sameName = Monitor("path-1", "TV", 1, 2);
        var currentSameName = Monitor("path-2", "tv", 1, 2);
        var currentDifferentName = Monitor("path-2", "Other TV", 1, 2);
        var savedWithoutName = Monitor("path-1", "", 1, 2);

        Assert.True(MonitorMatcher.IsSameMonitor(sameName, currentSameName));
        Assert.True(MonitorMatcher.IsSameMonitor(savedWithoutName, currentDifferentName));
        Assert.False(MonitorMatcher.IsSameMonitor(sameName, currentDifferentName));
    }

    [Fact]
    public void IsSameMonitor_FallsBackToFriendlyName()
    {
        var saved = Monitor("", "Living Room TV", 0, 0);
        var current = Monitor("other-path", "living room tv", 0, 0);

        Assert.True(MonitorMatcher.IsSameMonitor(saved, current));
        Assert.False(MonitorMatcher.IsSameMonitor(saved, Monitor("other-path", "Bedroom TV")));
        Assert.False(MonitorMatcher.IsSameMonitor(Monitor(), Monitor()));
    }

    [Fact]
    public void IsSameMonitor_OverloadMatchesMonitorOptionIdentity()
    {
        var saved = Monitor("", "TV", 1, 2);
        var option = new MonitorOption
        {
            AdapterLow = 0,
            AdapterHigh = 0,
            TargetId = 0,
            DisplayName = "TV",
            Identity = Monitor("", "tv", 1, 2),
            Modes = Array.Empty<DisplayModeOption>(),
        };

        Assert.True(MonitorMatcher.IsSameMonitor(saved, option));
    }

    [Fact]
    public void CreateIdentity_CopiesTargetInfoAndHdrState()
    {
        var targetName = new ConsoleMode.Features.Display.Native.DisplayConfigNative.TargetDeviceName
        {
            MonitorDevicePath = "device-path",
            MonitorFriendlyDeviceName = "TV",
            EdidManufactureId = 1,
            EdidProductCodeId = 2,
            OutputTechnology = 5,
        };
        var hdr = new ConsoleMode.Features.Display.Native.DisplayConfigNative.HdrState(true, true, true, false);

        var identity = MonitorMatcher.CreateIdentity(
            new ConsoleMode.Features.Display.Native.DisplayConfigNative.Luid(),
            7,
            targetName,
            hdr);

        Assert.Equal("device-path", identity.DevicePath);
        Assert.Equal("TV", identity.FriendlyName);
        Assert.Equal(1, identity.EdidManufactureId);
        Assert.Equal(2, identity.EdidProductCodeId);
        Assert.Equal(5u, identity.OutputTechnology);
        Assert.True(identity.HdrSupported);
        Assert.True(identity.HdrEnabled);
        Assert.True(identity.HdrActive);
        Assert.False(identity.HdrLegacy);
    }
}
