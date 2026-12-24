using ConsoleMode.Localization;
using ConsoleMode.UI;

namespace ConsoleMode.Infrastructure;

internal static class SettingsNormalizer
{
    public static void Normalize(AppSettings settings)
    {
        settings.Language = Localizer.Normalize(settings.Language);
        settings.Theme = ThemeService.Normalize(settings.Theme);
        settings.Launcher = LauncherRegistry.Normalize(settings.Launcher);

        settings.ConsoleMode = settings.ConsoleMode?.Trim() ?? string.Empty;
        settings.PlaynitePath = settings.PlaynitePath?.Trim() ?? string.Empty;
        settings.PlayniteExitBehavior = PlayniteExitModes.Normalize(settings.PlayniteExitBehavior);

        if (string.IsNullOrWhiteSpace(settings.DesktopMode))
        {
            settings.DesktopMode = "Desktop";
        }

        var rules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (settings.GameProfiles is not null)
        {
            foreach (var pair in settings.GameProfiles)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
                {
                    continue;
                }

                rules[pair.Key.Trim()] = pair.Value.Trim();
            }
        }

        settings.GameProfiles = rules;

        settings.GracePeriodSeconds = Math.Max(0, settings.GracePeriodSeconds);
        settings.WinHoldSeconds = Math.Max(1, settings.WinHoldSeconds);
        settings.TVStartupSeconds = Math.Max(0, settings.TVStartupSeconds);

        settings.HAServer = string.IsNullOrWhiteSpace(settings.HAServer)
            ? "http://homeassistant.local:8123"
            : settings.HAServer.TrimEnd('/');
        settings.TVEntity = string.IsNullOrWhiteSpace(settings.TVEntity) ? "media_player.tv" : settings.TVEntity;
        settings.TVSource ??= string.Empty;
        settings.TVHdmiUri ??= string.Empty;
        settings.HAToken ??= string.Empty;
    }
}
