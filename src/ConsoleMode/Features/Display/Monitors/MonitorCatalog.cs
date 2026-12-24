using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Monitors;

public static class MonitorCatalog
{
    public static IReadOnlyList<MonitorOption> GetMonitors()
    {
        if (!DisplayConfigNative.TryQuery(
                DisplayConfigNative.QdcAllPaths,
                out var paths,
                out var modes,
                out var error))
        {
            AppLogger.Warn($"Failed to enumerate monitors: QueryDisplayConfig failed ({error}).");
            return Array.Empty<MonitorOption>();
        }

        var builders = new Dictionary<(uint, uint, uint), MonitorBuilder>();

        foreach (var path in paths)
        {
            if (!path.TargetInfo.TargetAvailable)
            {
                continue;
            }

            var key = (
                path.TargetInfo.AdapterId.LowPart,
                path.TargetInfo.AdapterId.HighPart,
                path.TargetInfo.Id);

            if (!builders.TryGetValue(key, out var builder))
            {
                builder = new MonitorBuilder(path.TargetInfo.AdapterId, path.TargetInfo.Id);
                builders[key] = builder;
            }

            builder.IsActive |= (path.Flags & DisplayConfigNative.PathActive) != 0;

            if (builder.SourceAdapter is null)
            {
                builder.SourceAdapter = path.SourceInfo.AdapterId;
                builder.SourceId = path.SourceInfo.Id;
            }

            if (string.IsNullOrEmpty(builder.GdiName))
            {
                builder.GdiName = DisplayConfigNative.TryGetSourceName(
                    path.SourceInfo.AdapterId,
                    path.SourceInfo.Id);
            }

            if (path.TargetInfo.ModeInfoIdx != DisplayConfigNative.ModeIdxInvalid &&
                path.TargetInfo.ModeInfoIdx < modes.Length)
            {
                var targetMode = modes[(int)path.TargetInfo.ModeInfoIdx];
                if (targetMode.InfoType == DisplayConfigNative.ModeInfoTypeTarget)
                {
                    builder.CurrentWidth = targetMode.TargetMode.TargetVideoSignalInfo.ActiveSize.Cx;
                    builder.CurrentHeight = targetMode.TargetMode.TargetVideoSignalInfo.ActiveSize.Cy;
                }
            }

            if (path.TargetInfo.RefreshRate.Denominator != 0)
            {
                builder.CurrentRefresh = (uint)Math.Round(
                    (double)path.TargetInfo.RefreshRate.Numerator / path.TargetInfo.RefreshRate.Denominator);
            }
        }

        var monitors = new List<MonitorOption>(builders.Count);
        var position = 0;

        foreach (var builder in builders.Values)
        {
            position++;

            var targetName = DisplayConfigNative.TryGetTargetName(builder.AdapterId, builder.TargetId);
            var hdr = DisplayConfigNative.TryGetHdrState(builder.AdapterId, builder.TargetId);

            var identity = MonitorMatcher.CreateIdentity(builder.AdapterId, builder.TargetId, targetName, hdr);

            var gdiName = DisplayConfigNative.TryFindGdiDeviceForMonitorPath(identity.DevicePath);
            if (string.IsNullOrWhiteSpace(gdiName))
            {
                gdiName = builder.GdiName;
            }

            var modeSet = new HashSet<(uint, uint, uint)>();

            if (!string.IsNullOrWhiteSpace(gdiName) &&
                DisplayConfigNative.TryEnumDisplayModes(gdiName, out var rawModes))
            {
                foreach (var mode in rawModes)
                {
                    modeSet.Add(mode);
                }
            }

            if (builder.CurrentWidth >= 640 &&
                builder.CurrentHeight >= 480 &&
                builder.CurrentRefresh > 0)
            {
                modeSet.Add((builder.CurrentWidth, builder.CurrentHeight, builder.CurrentRefresh));
            }

            if (modeSet.Count == 0 &&
                DisplayConfigNative.TryGetTargetPreferredMode(builder.AdapterId, builder.TargetId) is { } preferred)
            {
                var signal = preferred.TargetMode.TargetVideoSignalInfo;
                var refresh = signal.VSyncFreq.Denominator != 0
                    ? (uint)Math.Round((double)signal.VSyncFreq.Numerator / signal.VSyncFreq.Denominator)
                    : 60;
                modeSet.Add((preferred.Width, preferred.Height, refresh));
            }

            var modeOptions = modeSet
                .Select(mode => new DisplayModeOption
                {
                    Width = mode.Item1,
                    Height = mode.Item2,
                    RefreshHz = mode.Item3,
                })
                .OrderByDescending(mode => mode.Width)
                .ThenByDescending(mode => mode.Height)
                .ThenByDescending(mode => mode.RefreshHz)
                .ToList();

            monitors.Add(new MonitorOption
            {
                AdapterLow = builder.AdapterId.LowPart,
                AdapterHigh = builder.AdapterId.HighPart,
                TargetId = builder.TargetId,
                DisplayName = MonitorMatcher.BuildDisplayName(identity, position),
                Identity = identity,
                HdrSupported = identity.HdrSupported == true,
                IsActive = builder.IsActive,
                CurrentWidth = builder.CurrentWidth,
                CurrentHeight = builder.CurrentHeight,
                CurrentRefreshHz = builder.CurrentRefresh,
                Modes = modeOptions,
            });
        }

        return monitors
            .OrderByDescending(monitor => monitor.IsActive)
            .ThenBy(monitor => monitor.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private sealed class MonitorBuilder
    {
        public MonitorBuilder(DisplayConfigNative.Luid adapterId, uint targetId)
        {
            AdapterId = adapterId;
            TargetId = targetId;
        }

        public DisplayConfigNative.Luid AdapterId { get; }
        public uint TargetId { get; }
        public bool IsActive { get; set; }
        public DisplayConfigNative.Luid? SourceAdapter { get; set; }
        public uint SourceId { get; set; }
        public string? GdiName { get; set; }
        public uint CurrentWidth { get; set; }
        public uint CurrentHeight { get; set; }
        public uint CurrentRefresh { get; set; }
    }
}
