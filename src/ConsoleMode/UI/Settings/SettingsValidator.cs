using ConsoleMode.Localization;

namespace ConsoleMode.UI.Settings;

internal static class SettingsValidator
{
    public static bool TryValidate(AppSettings settings, out string error)
    {
        if (settings.TVControl && string.IsNullOrWhiteSpace(settings.HAToken))
        {
            error = Localizer.Get("ValidationTokenRequired");
            return false;
        }

        if (settings.TVControl && string.IsNullOrWhiteSpace(settings.HAServer))
        {
            error = Localizer.Get("ValidationServerRequired");
            return false;
        }

        error = string.Empty;
        return true;
    }
}
