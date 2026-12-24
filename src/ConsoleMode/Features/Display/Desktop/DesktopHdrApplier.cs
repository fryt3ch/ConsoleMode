using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Desktop;

internal static class DesktopHdrApplier
{
    public static void ApplyHdrStates(DisplayProfileFile profile)
    {
        var hasHdr = profile.Modes.Any(mode =>
            mode.InfoType == DisplayConfigNative.ModeInfoTypeTarget &&
            mode.Monitor is { HdrSupported: true, HdrEnabled: not null });

        if (!hasHdr)
        {
            return;
        }

        try
        {
            Thread.Sleep(250);

            if (!DisplayConfigNative.TryQuery(
                    DisplayConfigNative.QdcOnlyActivePaths,
                    out _,
                    out var modes,
                    out var queryError))
            {
                AppLogger.Warn($"HDR apply skipped: QueryDisplayConfig failed ({queryError}).");
                return;
            }

            var targets = DesktopLayoutMatcher.BuildTargets(modes);

            foreach (var mode in profile.Modes)
            {
                if (mode.InfoType != DisplayConfigNative.ModeInfoTypeTarget ||
                    mode.Monitor is not { HdrSupported: true, HdrEnabled: not null })
                {
                    continue;
                }

                var monitorName = MonitorDisplayName(mode.Monitor);
                var match = targets.FirstOrDefault(target => DesktopLayoutMatcher.IsSameMonitor(mode.Monitor, target));
                if (match is null)
                {
                    AppLogger.Warn($"HDR: monitor '{monitorName}' not found.");
                    continue;
                }

                var current = DisplayConfigNative.TryGetHdrState(match.AdapterId, match.TargetId);
                if (current is null)
                {
                    AppLogger.Warn($"HDR: state is unavailable for '{monitorName}'.");
                    continue;
                }

                if (!current.Value.Supported)
                {
                    AppLogger.Info($"HDR: not supported on '{monitorName}'.");
                    continue;
                }

                var desired = mode.Monitor.HdrEnabled.Value;
                if (current.Value.Enabled == desired)
                {
                    continue;
                }

                if (DisplayConfigNative.TrySetHdrState(match.AdapterId, match.TargetId, desired, out var setError))
                {
                    AppLogger.Info($"HDR {(desired ? "enabled" : "disabled")} on '{monitorName}'.");
                }
                else
                {
                    AppLogger.Warn($"Failed to set HDR on '{monitorName}' ({setError}).");
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to apply HDR states", ex);
        }
    }

    private static string MonitorDisplayName(DisplayMonitorModel monitor)
    {
        if (!string.IsNullOrWhiteSpace(monitor.FriendlyName))
        {
            return monitor.FriendlyName;
        }

        return !string.IsNullOrWhiteSpace(monitor.DevicePath)
            ? monitor.DevicePath
            : "display";
    }
}
