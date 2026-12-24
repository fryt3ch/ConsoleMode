using ConsoleMode.Engine;

namespace ConsoleMode.UI;

public interface ISettingsHost : IEngineStatusProvider
{
    Task ApplySettingsAsync(AppSettings settings, bool autostart);
    Task SetLanguageAsync(string language);
    Task SetThemeAsync(string theme);
    Task ToggleMonitoringAsync();
    Task SaveGameRulesAsync(Dictionary<string, string> rules);
    Task<string?> SetSteamIntroAsync(bool enabled);
}
