using ConsoleMode.Features.Display.Desktop;
using ConsoleMode.Features.Display.Native;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class DesktopLayoutConverterTests
{
    [Fact]
    public void TryToNative_RejectsProfileWithoutPathsOrModes()
    {
        var empty = new DisplayProfileFile();

        Assert.False(DesktopLayoutConverter.TryToNative(empty, out _, out _, out var error));
        Assert.Equal("Profile has no display paths or modes.", error);
    }

    [Fact]
    public void TryToNative_ConvertsSourceAndTargetModes()
    {
        var profile = new DisplayProfileFile
        {
            Paths =
            [
                new DisplayPathModel
                {
                    SourceAdapterLow = 1,
                    SourceId = 2,
                    SourceModeIndex = 0,
                    TargetAdapterLow = 1,
                    TargetId = 3,
                    TargetModeIndex = 1,
                    OutputTechnology = 5,
                    RefreshNumerator = 60,
                    RefreshDenominator = 1,
                    TargetAvailable = true,
                    Flags = 1,
                },
            ],
            Modes =
            [
                new DisplayModeModel
                {
                    InfoType = DisplayConfigNative.ModeInfoTypeSource,
                    Id = 2,
                    AdapterLow = 1,
                    Source = new DisplaySourceModeModel
                    {
                        Width = 1920,
                        Height = 1080,
                        PixelFormat = 4,
                        PositionX = 10,
                        PositionY = 20,
                    },
                },
                new DisplayModeModel
                {
                    InfoType = DisplayConfigNative.ModeInfoTypeTarget,
                    Id = 3,
                    AdapterLow = 1,
                    Target = new DisplayTargetModeModel
                    {
                        VSyncNumerator = 60,
                        VSyncDenominator = 1,
                        ActiveWidth = 1920,
                        ActiveHeight = 1080,
                    },
                },
            ],
        };

        Assert.True(DesktopLayoutConverter.TryToNative(profile, out var paths, out var modes, out var error));
        Assert.Null(error);
        Assert.Single(paths);
        Assert.Equal(2, modes.Length);
        Assert.Equal(1920u, modes[0].SourceMode.Width);
        Assert.Equal(10, modes[0].SourceMode.Position.X);
        Assert.Equal(20, modes[0].SourceMode.Position.Y);
        Assert.Equal(60u, modes[1].TargetMode.TargetVideoSignalInfo.VSyncFreq.Numerator);
    }

    [Fact]
    public void TryToNative_RejectsOutOfRangeModeIndices()
    {
        var profile = new DisplayProfileFile
        {
            Paths =
            [
                new DisplayPathModel
                {
                    SourceModeIndex = 0,
                    TargetModeIndex = 5,
                },
            ],
            Modes =
            [
                new DisplayModeModel { InfoType = DisplayConfigNative.ModeInfoTypeSource },
            ],
        };

        Assert.False(DesktopLayoutConverter.TryToNative(profile, out _, out _, out var error));
        Assert.Equal("Profile contains invalid mode indices.", error);
    }

    [Fact]
    public void Compact_SkipsUnavailablePathsAndRemapsModeIndices()
    {
        var rawModes = new[]
        {
            new DisplayConfigNative.ModeInfo { InfoType = 99 },
            new DisplayConfigNative.ModeInfo { InfoType = DisplayConfigNative.ModeInfoTypeSource, Id = 2 },
            new DisplayConfigNative.ModeInfo { InfoType = DisplayConfigNative.ModeInfoTypeTarget, Id = 3 },
        };
        var validPath = new DisplayConfigNative.PathInfo
        {
            SourceInfo = new DisplayConfigNative.PathSourceInfo { ModeInfoIdx = 1 },
            TargetInfo = new DisplayConfigNative.PathTargetInfo
            {
                ModeInfoIdx = 2,
                TargetAvailable = true,
            },
        };
        var unavailablePath = new DisplayConfigNative.PathInfo
        {
            SourceInfo = new DisplayConfigNative.PathSourceInfo { ModeInfoIdx = 1 },
            TargetInfo = new DisplayConfigNative.PathTargetInfo
            {
                ModeInfoIdx = 2,
                TargetAvailable = false,
            },
        };

        var (paths, modes) = DesktopLayoutConverter.Compact([validPath, unavailablePath], rawModes);

        Assert.Single(paths);
        Assert.Equal(2, modes.Length);
        Assert.Equal(0u, paths[0].SourceInfo.ModeInfoIdx);
        Assert.Equal(1u, paths[0].TargetInfo.ModeInfoIdx);
    }
}
