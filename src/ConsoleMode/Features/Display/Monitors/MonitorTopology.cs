using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Monitors;

internal static class MonitorTopology
{
    private const uint PixelFormat32Bpp = 4;

    public static bool NeedsTopologyChange(
        DisplayConfigNative.PathInfo[] activePaths,
        DisplayConfigNative.ModeInfo[] activeModes,
        List<MonitorTargetPlan> plans)
    {
        foreach (var plan in plans)
        {
            if (!TryGetActiveState(
                    activePaths,
                    activeModes,
                    plan,
                    out _,
                    out _,
                    out _,
                    out _,
                    out var x,
                    out var y))
            {
                return true;
            }

            if (x != plan.X || y != plan.Y)
            {
                return true;
            }
        }

        foreach (var path in activePaths)
        {
            if ((path.Flags & DisplayConfigNative.PathActive) == 0)
            {
                continue;
            }

            var matched = plans.Any(plan =>
                plan.Monitor.AdapterLow == path.TargetInfo.AdapterId.LowPart &&
                plan.Monitor.AdapterHigh == path.TargetInfo.AdapterId.HighPart &&
                plan.Monitor.TargetId == path.TargetInfo.Id);

            if (!matched)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasModeMismatch(
        DisplayConfigNative.PathInfo[] activePaths,
        DisplayConfigNative.ModeInfo[] activeModes,
        List<MonitorTargetPlan> plans)
    {
        foreach (var plan in plans)
        {
            if (!TryGetActiveState(
                    activePaths,
                    activeModes,
                    plan,
                    out _,
                    out var width,
                    out var height,
                    out var refresh,
                    out _,
                    out _))
            {
                return true;
            }

            if (width != plan.Config.Width ||
                height != plan.Config.Height ||
                refresh != plan.Config.RefreshHz)
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryGetActiveState(
        DisplayConfigNative.PathInfo[] paths,
        DisplayConfigNative.ModeInfo[] modes,
        MonitorTargetPlan plan,
        out DisplayConfigNative.PathInfo path,
        out uint width,
        out uint height,
        out uint refresh,
        out int x,
        out int y)
    {
        path = default;
        width = 0;
        height = 0;
        refresh = 0;
        x = 0;
        y = 0;

        if (!TryFindTargetPath(
                paths,
                plan.Monitor.AdapterLow,
                plan.Monitor.AdapterHigh,
                plan.Monitor.TargetId,
                out path) ||
            (path.Flags & DisplayConfigNative.PathActive) == 0)
        {
            return false;
        }

        var sourceMode = FindMode(
            path.SourceInfo.ModeInfoIdx,
            modes,
            DisplayConfigNative.ModeInfoTypeSource);
        var targetMode = FindMode(
            path.TargetInfo.ModeInfoIdx,
            modes,
            DisplayConfigNative.ModeInfoTypeTarget);

        if (sourceMode is null || targetMode is null)
        {
            return false;
        }

        width = sourceMode.Value.SourceMode.Width;
        height = sourceMode.Value.SourceMode.Height;
        x = sourceMode.Value.SourceMode.Position.X;
        y = sourceMode.Value.SourceMode.Position.Y;

        var signal = targetMode.Value.TargetMode.TargetVideoSignalInfo;
        refresh = signal.VSyncFreq.Denominator != 0
            ? (uint)Math.Round((double)signal.VSyncFreq.Numerator / signal.VSyncFreq.Denominator)
            : (uint)Math.Round(
                (double)path.TargetInfo.RefreshRate.Numerator /
                Math.Max(1u, path.TargetInfo.RefreshRate.Denominator));

        return true;
    }

    public static bool TryBuildConfig(
        DisplayConfigNative.PathInfo[] paths,
        DisplayConfigNative.ModeInfo[] modes,
        List<MonitorTargetPlan> plans,
        out DisplayConfigNative.PathInfo[] pathArray,
        out DisplayConfigNative.ModeInfo[] modeArray)
    {
        var builtPaths = new List<DisplayConfigNative.PathInfo>();
        var builtModes = new List<DisplayConfigNative.ModeInfo>();

        foreach (var plan in plans)
        {
            if (!TryFindTargetPath(
                    paths,
                    plan.Monitor.AdapterLow,
                    plan.Monitor.AdapterHigh,
                    plan.Monitor.TargetId,
                    out var path))
            {
                continue;
            }

            if (!TryBuildTargetMode(
                    path,
                    modes,
                    plan.X,
                    plan.Y,
                    out var sourceMode,
                    out var targetMode,
                    out var modeError))
            {
                AppLogger.Warn(
                    $"Failed to build a mode for '{plan.Monitor.DisplayName}' ({modeError}).");

                if (plan.IsPrimary)
                {
                    pathArray = Array.Empty<DisplayConfigNative.PathInfo>();
                    modeArray = Array.Empty<DisplayConfigNative.ModeInfo>();
                    return false;
                }

                continue;
            }

            path.Flags = DisplayConfigNative.PathActive;
            path.SourceInfo.StatusFlags = DisplayConfigNative.PathActive;
            path.TargetInfo.StatusFlags = DisplayConfigNative.PathActive;
            path.SourceInfo.ModeInfoIdx = (uint)builtModes.Count;
            builtModes.Add(sourceMode);
            path.TargetInfo.ModeInfoIdx = (uint)builtModes.Count;
            builtModes.Add(targetMode);
            builtPaths.Add(path);
        }

        pathArray = builtPaths.ToArray();
        modeArray = builtModes.ToArray();
        return pathArray.Length > 0;
    }

    private static bool TryBuildTargetMode(
        DisplayConfigNative.PathInfo path,
        DisplayConfigNative.ModeInfo[] modes,
        int x,
        int y,
        out DisplayConfigNative.ModeInfo sourceMode,
        out DisplayConfigNative.ModeInfo targetMode,
        out string? error)
    {
        error = null;

        var hasSourceMode =
            path.SourceInfo.ModeInfoIdx != DisplayConfigNative.ModeIdxInvalid &&
            path.SourceInfo.ModeInfoIdx < modes.Length &&
            modes[(int)path.SourceInfo.ModeInfoIdx].InfoType == DisplayConfigNative.ModeInfoTypeSource;

        var hasTargetMode =
            path.TargetInfo.ModeInfoIdx != DisplayConfigNative.ModeIdxInvalid &&
            path.TargetInfo.ModeInfoIdx < modes.Length &&
            modes[(int)path.TargetInfo.ModeInfoIdx].InfoType == DisplayConfigNative.ModeInfoTypeTarget;

        if (hasSourceMode && hasTargetMode)
        {
            sourceMode = modes[(int)path.SourceInfo.ModeInfoIdx];
            targetMode = modes[(int)path.TargetInfo.ModeInfoIdx];
        }
        else
        {
            var preferred = DisplayConfigNative.TryGetTargetPreferredMode(
                path.TargetInfo.AdapterId,
                path.TargetInfo.Id);

            if (preferred is null)
            {
                sourceMode = default;
                targetMode = default;
                error = "preferred mode unavailable";
                return false;
            }

            sourceMode = new DisplayConfigNative.ModeInfo
            {
                InfoType = DisplayConfigNative.ModeInfoTypeSource,
                Id = path.SourceInfo.Id,
                AdapterId = path.SourceInfo.AdapterId,
                SourceMode = new DisplayConfigNative.SourceMode
                {
                    Width = preferred.Value.Width,
                    Height = preferred.Value.Height,
                    PixelFormat = PixelFormat32Bpp,
                    Position = new DisplayConfigNative.PointL { X = 0, Y = 0 },
                },
            };

            targetMode = new DisplayConfigNative.ModeInfo
            {
                InfoType = DisplayConfigNative.ModeInfoTypeTarget,
                Id = path.TargetInfo.Id,
                AdapterId = path.TargetInfo.AdapterId,
                TargetMode = preferred.Value.TargetMode,
            };
        }

        sourceMode.SourceMode.Position = new DisplayConfigNative.PointL { X = x, Y = y };
        return true;
    }

    public static bool HasOverlap(List<MonitorTargetPlan> plans)
    {
        for (var i = 0; i < plans.Count; i++)
        {
            for (var j = i + 1; j < plans.Count; j++)
            {
                if (RectanglesOverlap(plans[i], plans[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool RectanglesOverlap(MonitorTargetPlan left, MonitorTargetPlan right)
    {
        var leftRight = (long)left.X + left.Config.Width;
        var rightRight = (long)right.X + right.Config.Width;
        var leftBottom = (long)left.Y + left.Config.Height;
        var rightBottom = (long)right.Y + right.Config.Height;

        return left.X < rightRight &&
               right.X < leftRight &&
               left.Y < rightBottom &&
               right.Y < leftBottom;
    }

    public static DisplayConfigNative.ModeInfo? FindMode(
        uint index,
        DisplayConfigNative.ModeInfo[] modes,
        uint infoType)
    {
        if (index == DisplayConfigNative.ModeIdxInvalid || index >= modes.Length)
        {
            return null;
        }

        var mode = modes[(int)index];
        return mode.InfoType == infoType ? mode : null;
    }

    public static bool TryFindTargetPath(
        DisplayConfigNative.PathInfo[] paths,
        uint adapterLow,
        uint adapterHigh,
        uint targetId,
        out DisplayConfigNative.PathInfo path)
    {
        path = default;
        var found = false;

        foreach (var candidate in paths)
        {
            if (candidate.TargetInfo.AdapterId.LowPart != adapterLow ||
                candidate.TargetInfo.AdapterId.HighPart != adapterHigh ||
                candidate.TargetInfo.Id != targetId)
            {
                continue;
            }

            if (!found || (candidate.Flags & DisplayConfigNative.PathActive) != 0)
            {
                path = candidate;
                found = true;
            }

            if ((candidate.Flags & DisplayConfigNative.PathActive) != 0)
            {
                return true;
            }
        }

        return found;
    }
}
