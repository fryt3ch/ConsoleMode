using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Desktop;

internal static class DesktopLayoutMatcher
{
    public static void MatchAdapterIds(
        DisplayConfigNative.PathInfo[] paths,
        DisplayConfigNative.ModeInfo[] modes,
        DisplayConfigNative.PathInfo[] currentPaths)
    {
        for (var i = 0; i < paths.Length; i++)
        {
            for (var j = 0; j < currentPaths.Length; j++)
            {
                var path = paths[i];
                var current = currentPaths[j];

                if (path.SourceInfo.Id != current.SourceInfo.Id ||
                    path.TargetInfo.Id != current.TargetInfo.Id)
                {
                    continue;
                }

                path.SourceInfo.AdapterId = current.SourceInfo.AdapterId;
                path.TargetInfo.AdapterId = current.TargetInfo.AdapterId;
                paths[i] = path;
                break;
            }
        }

        SyncModeAdapters(paths, modes);
    }

    public static void MatchMonitors(
        DisplayProfileFile profile,
        DisplayConfigNative.PathInfo[] paths,
        DisplayConfigNative.ModeInfo[] modes,
        DisplayConfigNative.PathInfo[] currentPaths,
        List<CurrentTarget> currentTargets)
    {
        for (var i = 0; i < profile.Modes.Count && i < modes.Length; i++)
        {
            var savedMode = profile.Modes[i];
            if (savedMode.InfoType != DisplayConfigNative.ModeInfoTypeTarget ||
                savedMode.Monitor is null)
            {
                continue;
            }

            var oldAdapter = modes[i].AdapterId;
            var oldTargetId = modes[i].Id;
            var match = currentTargets.FirstOrDefault(target => IsSameMonitor(savedMode.Monitor, target));
            if (match is null)
            {
                continue;
            }

            for (var p = 0; p < paths.Length; p++)
            {
                var path = paths[p];

                if (path.TargetInfo.AdapterId.LowPart != oldAdapter.LowPart ||
                    path.TargetInfo.AdapterId.HighPart != oldAdapter.HighPart ||
                    path.TargetInfo.Id != oldTargetId)
                {
                    continue;
                }

                path.TargetInfo.AdapterId = match.AdapterId;
                path.TargetInfo.Id = match.TargetId;

                var foundCurrentPath = false;
                var currentPath = default(DisplayConfigNative.PathInfo);

                for (var c = 0; c < currentPaths.Length; c++)
                {
                    var candidate = currentPaths[c];
                    if (candidate.TargetInfo.AdapterId.LowPart != match.AdapterId.LowPart ||
                        candidate.TargetInfo.AdapterId.HighPart != match.AdapterId.HighPart ||
                        candidate.TargetInfo.Id != match.TargetId)
                    {
                        continue;
                    }

                    currentPath = candidate;
                    foundCurrentPath = true;
                    break;
                }

                path.SourceInfo.AdapterId = foundCurrentPath
                    ? currentPath.SourceInfo.AdapterId
                    : match.AdapterId;

                paths[p] = path;
            }
        }

        SyncModeAdapters(paths, modes);
    }

    public static void MatchAdapterIdsRadical(
        DisplayConfigNative.PathInfo[] paths,
        DisplayConfigNative.ModeInfo[] modes,
        DisplayConfigNative.PathInfo[] currentPaths)
    {
        for (var i = 0; i < paths.Length; i++)
        {
            for (var j = 0; j < currentPaths.Length; j++)
            {
                var path = paths[i];
                var current = currentPaths[j];

                if (path.SourceInfo.Id != current.SourceInfo.Id ||
                    path.TargetInfo.Id != current.TargetInfo.Id)
                {
                    continue;
                }

                var oldLow = path.SourceInfo.AdapterId.LowPart;
                var newLow = current.SourceInfo.AdapterId.LowPart;
                var newHigh = current.SourceInfo.AdapterId.HighPart;

                for (var k = 0; k < paths.Length; k++)
                {
                    var candidate = paths[k];

                    if (candidate.SourceInfo.AdapterId.LowPart == oldLow)
                    {
                        candidate.SourceInfo.AdapterId = new DisplayConfigNative.Luid
                        {
                            LowPart = newLow,
                            HighPart = newHigh,
                        };
                    }

                    if (candidate.TargetInfo.AdapterId.LowPart == oldLow)
                    {
                        candidate.TargetInfo.AdapterId = new DisplayConfigNative.Luid
                        {
                            LowPart = newLow,
                            HighPart = newHigh,
                        };
                    }

                    paths[k] = candidate;
                }

                for (var k = 0; k < modes.Length; k++)
                {
                    var mode = modes[k];
                    if (mode.AdapterId.LowPart == oldLow)
                    {
                        mode.AdapterId = new DisplayConfigNative.Luid
                        {
                            LowPart = newLow,
                            HighPart = newHigh,
                        };
                        modes[k] = mode;
                    }
                }

                break;
            }
        }
    }

    public static void SyncModeAdapters(
        DisplayConfigNative.PathInfo[] paths,
        DisplayConfigNative.ModeInfo[] modes)
    {
        for (var i = 0; i < modes.Length; i++)
        {
            var mode = modes[i];

            if (mode.InfoType == DisplayConfigNative.ModeInfoTypeTarget)
            {
                foreach (var path in paths)
                {
                    if (path.TargetInfo.ModeInfoIdx != i && path.TargetInfo.Id != mode.Id)
                    {
                        continue;
                    }

                    mode.AdapterId = path.TargetInfo.AdapterId;
                    mode.Id = path.TargetInfo.Id;
                    modes[i] = mode;
                    break;
                }
            }
            else if (mode.InfoType == DisplayConfigNative.ModeInfoTypeSource)
            {
                foreach (var path in paths)
                {
                    if (path.SourceInfo.ModeInfoIdx != i && path.SourceInfo.Id != mode.Id)
                    {
                        continue;
                    }

                    mode.AdapterId = path.SourceInfo.AdapterId;
                    mode.Id = path.SourceInfo.Id;
                    modes[i] = mode;
                    break;
                }
            }
        }
    }

    public static List<CurrentTarget> BuildTargets(DisplayConfigNative.ModeInfo[] modes)
    {
        var result = new List<CurrentTarget>();

        foreach (var mode in modes)
        {
            if (mode.InfoType != DisplayConfigNative.ModeInfoTypeTarget)
            {
                continue;
            }

            var name = DisplayConfigNative.TryGetTargetName(mode.AdapterId, mode.Id);
            result.Add(new CurrentTarget(
                mode.AdapterId,
                mode.Id,
                name?.MonitorDevicePath ?? string.Empty,
                name?.MonitorFriendlyDeviceName ?? string.Empty,
                name?.EdidManufactureId ?? 0,
                name?.EdidProductCodeId ?? 0));
        }

        return result;
    }

    public static bool IsSameMonitor(DisplayMonitorModel saved, CurrentTarget current)
    {
        if (!string.IsNullOrWhiteSpace(saved.DevicePath) &&
            string.Equals(saved.DevicePath, current.DevicePath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (saved.EdidManufactureId != 0 &&
            saved.EdidManufactureId == current.EdidManufactureId &&
            saved.EdidProductCodeId == current.EdidProductCodeId)
        {
            if (string.IsNullOrWhiteSpace(saved.FriendlyName) ||
                string.IsNullOrWhiteSpace(current.FriendlyName) ||
                string.Equals(saved.FriendlyName, current.FriendlyName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return !string.IsNullOrWhiteSpace(saved.FriendlyName) &&
               string.Equals(saved.FriendlyName, current.FriendlyName, StringComparison.OrdinalIgnoreCase);
    }

    public sealed record CurrentTarget(
        DisplayConfigNative.Luid AdapterId,
        uint TargetId,
        string DevicePath,
        string FriendlyName,
        ushort EdidManufactureId,
        ushort EdidProductCodeId);
}
