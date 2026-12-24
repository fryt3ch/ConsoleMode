using ConsoleMode.Features.Display.Models;

namespace ConsoleMode.Features.Display.Profiles;

internal static class MonitorProfileNormalizer
{
    public static void Normalize(MonitorProfileFile profile)
    {
        profile.Monitors ??= new List<MonitorConfigFile>();
        if (profile.Monitors.Count == 0)
        {
            return;
        }

        var enabled = profile.Monitors.Where(monitor => monitor.Enabled).ToList();
        var primary = profile.Monitors.FirstOrDefault(monitor => monitor.Primary && monitor.Enabled) ??
                      enabled.FirstOrDefault() ??
                      profile.Monitors[0];

        var offsetX = primary.X;
        var offsetY = primary.Y;

        foreach (var monitor in profile.Monitors)
        {
            monitor.Primary = ReferenceEquals(monitor, primary);
            monitor.X -= offsetX;
            monitor.Y -= offsetY;
        }
    }
}
