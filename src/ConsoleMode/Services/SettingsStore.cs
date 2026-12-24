using System.Text.Json;
using ConsoleMode.Infrastructure;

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

        SettingsNormalizer.Normalize(settings);
        return settings;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            SettingsNormalizer.Normalize(settings);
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
            SettingsNormalizer.Normalize(settings);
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

}
