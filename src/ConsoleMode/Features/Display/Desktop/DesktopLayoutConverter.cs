using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Desktop;

internal static class DesktopLayoutConverter
{
    public static (DisplayConfigNative.PathInfo[] Paths, DisplayConfigNative.ModeInfo[] Modes) Compact(
        DisplayConfigNative.PathInfo[] rawPaths,
        DisplayConfigNative.ModeInfo[] rawModes)
    {
        var modeMap = new int[rawModes.Length];
        var modes = new List<DisplayConfigNative.ModeInfo>();

        for (var i = 0; i < rawModes.Length; i++)
        {
            var mode = rawModes[i];
            if (mode.InfoType != DisplayConfigNative.ModeInfoTypeSource &&
                mode.InfoType != DisplayConfigNative.ModeInfoTypeTarget)
            {
                modeMap[i] = -1;
                continue;
            }

            modeMap[i] = modes.Count;
            modes.Add(mode);
        }

        var paths = new List<DisplayConfigNative.PathInfo>();
        foreach (var path in rawPaths)
        {
            if (!path.TargetInfo.TargetAvailable)
            {
                continue;
            }

            var copy = path;
            copy.SourceInfo.ModeInfoIdx = Remap(copy.SourceInfo.ModeInfoIdx, modeMap);
            copy.TargetInfo.ModeInfoIdx = Remap(copy.TargetInfo.ModeInfoIdx, modeMap);

            if (copy.SourceInfo.ModeInfoIdx == DisplayConfigNative.ModeIdxInvalid ||
                copy.TargetInfo.ModeInfoIdx == DisplayConfigNative.ModeIdxInvalid)
            {
                continue;
            }

            paths.Add(copy);
        }

        return (paths.ToArray(), modes.ToArray());
    }

    private static uint Remap(uint index, int[] map)
    {
        if (index == DisplayConfigNative.ModeIdxInvalid || index >= (uint)map.Length)
        {
            return DisplayConfigNative.ModeIdxInvalid;
        }

        var mapped = map[index];
        return mapped < 0 ? DisplayConfigNative.ModeIdxInvalid : (uint)mapped;
    }

    public static bool TryToNative(
        DisplayProfileFile profile,
        out DisplayConfigNative.PathInfo[] paths,
        out DisplayConfigNative.ModeInfo[] modes,
        out string? error)
    {
        paths = Array.Empty<DisplayConfigNative.PathInfo>();
        modes = Array.Empty<DisplayConfigNative.ModeInfo>();
        error = null;

        if (profile.Paths.Count == 0 || profile.Modes.Count == 0)
        {
            error = "Profile has no display paths or modes.";
            return false;
        }

        var modeArray = new DisplayConfigNative.ModeInfo[profile.Modes.Count];
        for (var i = 0; i < profile.Modes.Count; i++)
        {
            var model = profile.Modes[i];
            var mode = new DisplayConfigNative.ModeInfo
            {
                InfoType = model.InfoType,
                Id = model.Id,
                AdapterId = new DisplayConfigNative.Luid
                {
                    LowPart = model.AdapterLow,
                    HighPart = model.AdapterHigh,
                },
            };

            if (model.InfoType == DisplayConfigNative.ModeInfoTypeTarget && model.Target is not null)
            {
                mode.TargetMode = new DisplayConfigNative.TargetMode
                {
                    TargetVideoSignalInfo = new DisplayConfigNative.VideoSignalInfo
                    {
                        PixelRate = model.Target.PixelRate,
                        HSyncFreq = new DisplayConfigNative.Rational
                        {
                            Numerator = model.Target.HSyncNumerator,
                            Denominator = model.Target.HSyncDenominator,
                        },
                        VSyncFreq = new DisplayConfigNative.Rational
                        {
                            Numerator = model.Target.VSyncNumerator,
                            Denominator = model.Target.VSyncDenominator,
                        },
                        ActiveSize = new DisplayConfigNative.Region2D
                        {
                            Cx = model.Target.ActiveWidth,
                            Cy = model.Target.ActiveHeight,
                        },
                        TotalSize = new DisplayConfigNative.Region2D
                        {
                            Cx = model.Target.TotalWidth,
                            Cy = model.Target.TotalHeight,
                        },
                        VideoStandard = model.Target.VideoStandard,
                        ScanLineOrdering = model.Target.ScanLineOrdering,
                    },
                };
            }
            else if (model.InfoType == DisplayConfigNative.ModeInfoTypeSource && model.Source is not null)
            {
                mode.SourceMode = new DisplayConfigNative.SourceMode
                {
                    Width = model.Source.Width,
                    Height = model.Source.Height,
                    PixelFormat = model.Source.PixelFormat,
                    Position = new DisplayConfigNative.PointL
                    {
                        X = model.Source.PositionX,
                        Y = model.Source.PositionY,
                    },
                };
            }

            modeArray[i] = mode;
        }

        var pathArray = new DisplayConfigNative.PathInfo[profile.Paths.Count];
        for (var i = 0; i < profile.Paths.Count; i++)
        {
            var model = profile.Paths[i];
            if (model.SourceModeIndex >= modeArray.Length || model.TargetModeIndex >= modeArray.Length)
            {
                error = "Profile contains invalid mode indices.";
                return false;
            }

            pathArray[i] = new DisplayConfigNative.PathInfo
            {
                SourceInfo = new DisplayConfigNative.PathSourceInfo
                {
                    AdapterId = new DisplayConfigNative.Luid
                    {
                        LowPart = model.SourceAdapterLow,
                        HighPart = model.SourceAdapterHigh,
                    },
                    Id = model.SourceId,
                    ModeInfoIdx = model.SourceModeIndex,
                    StatusFlags = model.SourceStatusFlags,
                },
                TargetInfo = new DisplayConfigNative.PathTargetInfo
                {
                    AdapterId = new DisplayConfigNative.Luid
                    {
                        LowPart = model.TargetAdapterLow,
                        HighPart = model.TargetAdapterHigh,
                    },
                    Id = model.TargetId,
                    ModeInfoIdx = model.TargetModeIndex,
                    OutputTechnology = model.OutputTechnology,
                    Rotation = model.Rotation,
                    Scaling = model.Scaling,
                    RefreshRate = new DisplayConfigNative.Rational
                    {
                        Numerator = model.RefreshNumerator,
                        Denominator = model.RefreshDenominator,
                    },
                    ScanLineOrdering = model.ScanLineOrdering,
                    TargetAvailable = model.TargetAvailable,
                    StatusFlags = model.TargetStatusFlags,
                },
                Flags = model.Flags,
            };
        }

        paths = pathArray;
        modes = modeArray;
        return true;
    }
}
