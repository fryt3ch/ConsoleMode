using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Monitors;

internal static class MonitorHdrApplier
{
    public static void ApplyHdr(MonitorOption target, bool enabled)
    {
        try
        {
            Thread.Sleep(250);

            var current = DisplayConfigNative.TryGetHdrState(
                new DisplayConfigNative.Luid { LowPart = target.AdapterLow, HighPart = target.AdapterHigh },
                target.TargetId);

            if (current is null)
            {
                AppLogger.Warn($"HDR: state is unavailable for '{target.DisplayName}'.");
                return;
            }

            if (!current.Value.Supported)
            {
                AppLogger.Info($"HDR: not supported on '{target.DisplayName}'.");
                return;
            }

            if (current.Value.Enabled == enabled)
            {
                return;
            }

            if (DisplayConfigNative.TrySetHdrState(
                    new DisplayConfigNative.Luid { LowPart = target.AdapterLow, HighPart = target.AdapterHigh },
                    target.TargetId,
                    enabled,
                    out var error))
            {
                AppLogger.Info($"HDR {(enabled ? "enabled" : "disabled")} on '{target.DisplayName}'.");
            }
            else
            {
                AppLogger.Warn($"Failed to set HDR on '{target.DisplayName}' ({error}).");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to apply HDR state", ex);
        }
    }
}
