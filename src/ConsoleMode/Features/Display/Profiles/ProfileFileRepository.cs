using System.Text.Json;

namespace ConsoleMode.Features.Display.Profiles;

internal static class ProfileFileRepository
{
    public static void WriteProfileFile(string path, DisplayProfileFile profile)
    {
        var json = JsonSerializer.Serialize(profile, AppJsonContext.Default.DisplayProfileFile);
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    public static bool TryReadFile(string path, out DisplayProfileFile? profile, out string? errorKey)
    {
        profile = null;
        errorKey = null;

        try
        {
            var json = File.ReadAllText(path);
            profile = JsonSerializer.Deserialize(json, AppJsonContext.Default.DisplayProfileFile);
            if (profile is null)
            {
                errorKey = "ProfileReadFailed";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to read display profile '{path}'", ex);
            errorKey = "ProfileReadFailed";
            return false;
        }
    }

    public static void WriteMonitorProfileFile(string path, MonitorProfileFile profile)
    {
        var json = JsonSerializer.Serialize(profile, AppJsonContext.Default.MonitorProfileFile);
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    public static bool TryReadMonitorFile(string path, out MonitorProfileFile? profile, out string? errorKey)
    {
        profile = null;
        errorKey = null;

        try
        {
            var json = File.ReadAllText(path);
            var isCurrent = false;

            using (var document = JsonDocument.Parse(json))
            {
                isCurrent = document.RootElement.TryGetProperty("monitors", out var monitors) &&
                            monitors.ValueKind == JsonValueKind.Array;
            }

            if (isCurrent)
            {
                profile = JsonSerializer.Deserialize(json, AppJsonContext.Default.MonitorProfileFile);
            }
            else
            {
                var legacy = JsonSerializer.Deserialize(json, AppJsonContext.Default.LegacyMonitorProfileFile);
                if (legacy is not null)
                {
                    profile = new MonitorProfileFile
                    {
                        Version = 3,
                        Name = legacy.Name,
                        CreatedUtc = legacy.CreatedUtc,
                        AudioDevice = legacy.AudioDevice,
                        AudioBlacklist = legacy.AudioBlacklist ?? new List<AudioEndpointRef>(),
                    };

                    if (legacy.Width >= 640 && legacy.Height >= 480 && legacy.RefreshHz > 0)
                    {
                        profile.Monitors.Add(new MonitorConfigFile
                        {
                            Monitor = legacy.Monitor,
                            Width = legacy.Width,
                            Height = legacy.Height,
                            RefreshHz = legacy.RefreshHz,
                            X = 0,
                            Y = 0,
                            Primary = true,
                            Enabled = true,
                            HdrEnabled = legacy.HdrEnabled,
                        });
                    }
                }
            }

            if (profile is null)
            {
                errorKey = "ProfileReadFailed";
                return false;
            }

            MonitorProfileNormalizer.Normalize(profile);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to read display profile '{path}'", ex);
            errorKey = "ProfileReadFailed";
            return false;
        }
    }

    public static string? TryReadName(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("name", out var name) &&
                name.ValueKind == JsonValueKind.String)
            {
                var value = name.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to read display profile name '{path}'", ex);
        }

        return null;
    }
}
