using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Monitors;

internal static class MonitorMatcher
{
    public static DisplayMonitorModel CreateIdentity(
        DisplayConfigNative.Luid adapterId,
        uint targetId,
        DisplayConfigNative.TargetDeviceName? targetName,
        DisplayConfigNative.HdrState? hdr)
    {
        var identity = new DisplayMonitorModel
        {
            EdidManufactureId = targetName?.EdidManufactureId ?? 0,
            EdidProductCodeId = targetName?.EdidProductCodeId ?? 0,
            DevicePath = targetName?.MonitorDevicePath ?? string.Empty,
            FriendlyName = targetName?.MonitorFriendlyDeviceName ?? string.Empty,
            OutputTechnology = targetName?.OutputTechnology ?? 0,
        };

        if (hdr is not null)
        {
            identity.HdrSupported = hdr.Value.Supported;
            identity.HdrEnabled = hdr.Value.Enabled;
            identity.HdrActive = hdr.Value.Active;
            identity.HdrLegacy = hdr.Value.Legacy;
        }

        return identity;
    }

    public static bool IsSameMonitor(DisplayMonitorModel saved, DisplayMonitorModel current)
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

    public static bool IsSameMonitor(DisplayMonitorModel saved, MonitorOption current) =>
        IsSameMonitor(saved, current.Identity);

    public static string MonitorDisplayName(DisplayMonitorModel monitor) =>
        !string.IsNullOrWhiteSpace(monitor.FriendlyName)
            ? monitor.FriendlyName
            : !string.IsNullOrWhiteSpace(monitor.DevicePath)
                ? monitor.DevicePath
                : "display";

    public static string BuildDisplayName(DisplayMonitorModel identity, int position)
    {
        var friendly = identity.FriendlyName;
        var connector = OutputTechnologyName(identity.OutputTechnology);

        if (!string.IsNullOrWhiteSpace(friendly))
        {
            return string.IsNullOrWhiteSpace(connector) ? friendly : $"{friendly} ({connector})";
        }

        return string.IsNullOrWhiteSpace(connector)
            ? $"Display {position}"
            : $"Display {position} ({connector})";
    }

    private static string OutputTechnologyName(uint technology) => technology switch
    {
        0 => "VGA",
        1 => "S-Video",
        2 => "Composite",
        3 => "Component",
        4 => "DVI",
        5 => "HDMI",
        6 => "LVDS",
        9 => "SDI",
        10 or 11 => "DisplayPort",
        12 or 13 => "UDI",
        15 => "Miracast",
        0x80000000 => "Internal",
        _ => string.Empty,
    };
}
