using System.Text.Json;
using ConsoleMode.Localization;

namespace ConsoleMode.Services;

public static class SettingsStore
{
    private static readonly object FileGate = new();
    private static readonly SemaphoreSlim SaveQueue = new(1, 1);

    public static AppSettings Load()
    {
        AppPaths.EnsureCreated();

        AppSettings settings;

        try
        {
            if (File.Exists(AppPaths.ConfigPath))
            {
                var json = File.ReadAllText(AppPaths.ConfigPath);
                settings = JsonSerializer.Deserialize(json, AppJsonContext.Default.AppSettings) ?? new AppSettings();
            }
            else
            {
                settings = new AppSettings();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to read config, using defaults", ex);
            settings = new AppSettings();
        }

        Normalize(settings);
        return settings;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Normalize(settings);
            var json = JsonSerializer.Serialize(settings, AppJsonContext.Default.AppSettings);
            WriteJsonFile(json);
            AppLogger.Info($"Settings saved to {AppPaths.ConfigPath}");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to save settings", ex);
            throw;
        }
    }

    public static async Task SaveAsync(AppSettings settings)
    {
        try
        {
            Normalize(settings);
            var json = JsonSerializer.Serialize(settings, AppJsonContext.Default.AppSettings);
            await SaveQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                await Task.Run(() => WriteJsonFile(json)).ConfigureAwait(false);
            }
            finally
            {
                SaveQueue.Release();
            }

            AppLogger.Info($"Settings saved to {AppPaths.ConfigPath}");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to save settings", ex);
            throw;
        }
    }

    private static void WriteJsonFile(string json)
    {
        lock (FileGate)
        {
            Directory.CreateDirectory(AppPaths.Root);
            var tempPath = AppPaths.ConfigPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, AppPaths.ConfigPath, overwrite: true);
        }
    }

    private static void Normalize(AppSettings settings)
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
