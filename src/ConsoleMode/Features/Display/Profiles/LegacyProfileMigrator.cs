using System.Text.Json;
using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Profiles;

internal sealed class LegacyProfileMigrator
{
    private readonly ProfileStore _store;

    public LegacyProfileMigrator(ProfileStore store)
    {
        _store = store;
    }

    public int MigrateLegacyProfiles()
    {
        _store.Index.EnsureDirectory();
        var migrated = 0;

        foreach (var entry in _store.Index.GetEntries())
        {
            if (string.Equals(entry.Id, ProfileStore.DesktopProfileId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (IsLegacyFile(entry.Path))
            {
                if (!ProfileFileRepository.TryReadFile(entry.Path, out var legacy, out _) || legacy is null)
                {
                    continue;
                }

                var converted = TryConvertLegacy(legacy);
                if (converted is null)
                {
                    AppLogger.Warn($"Could not migrate legacy display profile '{entry.Name}'.");
                    continue;
                }

                try
                {
                    BackupLegacy(entry.Path);
                    converted.Name = entry.Name;
                    converted.CreatedUtc = legacy.CreatedUtc;
                    ProfileFileRepository.WriteMonitorProfileFile(entry.Path, converted);
                    migrated++;
                }
                catch (Exception ex)
                {
                    AppLogger.Error($"Failed to migrate legacy display profile '{entry.Name}'", ex);
                }

                continue;
            }

            if (IsVersionTwoFile(entry.Path))
            {
                try
                {
                    if (ProfileFileRepository.TryReadMonitorFile(entry.Path, out var profile, out _) &&
                        profile is { Monitors.Count: > 0 })
                    {
                        profile.Name = entry.Name;
                        ProfileFileRepository.WriteMonitorProfileFile(entry.Path, profile);
                        migrated++;
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Error($"Failed to upgrade display profile '{entry.Name}'", ex);
                }
            }
        }

        if (migrated > 0)
        {
            _store.InvalidateSummaryCache();
            AppLogger.Info($"Migrated {migrated} display profile(s) to the multi-display format.");
        }

        return migrated;
    }

    private static bool IsLegacyFile(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("paths", out var paths) &&
                   paths.ValueKind == JsonValueKind.Array &&
                   paths.GetArrayLength() > 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsVersionTwoFile(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return !document.RootElement.TryGetProperty("monitors", out _) &&
                   document.RootElement.TryGetProperty("monitor", out _);
        }
        catch
        {
            return false;
        }
    }

    private static MonitorProfileFile? TryConvertLegacy(DisplayProfileFile legacy)
    {
        if (legacy.Paths.Count == 0)
        {
            return null;
        }

        var configs = new List<MonitorConfigFile>();

        foreach (var path in legacy.Paths)
        {
            if (!path.TargetAvailable)
            {
                continue;
            }

            var sourceMode = LegacyDisplayProfileLookup.FindMode(
                legacy,
                path.SourceModeIndex,
                path.SourceId,
                DisplayConfigNative.ModeInfoTypeSource);
            var targetMode = LegacyDisplayProfileLookup.FindMode(
                legacy,
                path.TargetModeIndex,
                path.TargetId,
                DisplayConfigNative.ModeInfoTypeTarget);

            var width = sourceMode?.Source?.Width ?? targetMode?.Target?.ActiveWidth ?? 0;
            var height = sourceMode?.Source?.Height ?? targetMode?.Target?.ActiveHeight ?? 0;

            uint refresh;
            if (targetMode?.Target is { VSyncDenominator: > 0 } target)
            {
                refresh = (uint)Math.Round(
                    (double)target.VSyncNumerator / target.VSyncDenominator);
            }
            else if (path.RefreshDenominator != 0)
            {
                refresh = (uint)Math.Round((double)path.RefreshNumerator / path.RefreshDenominator);
            }
            else
            {
                refresh = 0;
            }

            if (width < 640 || height < 480 || refresh == 0)
            {
                continue;
            }

            var monitor = targetMode?.Monitor ?? new DisplayMonitorModel();
            var position = sourceMode?.Source;
            var isPrimary = position is { PositionX: 0, PositionY: 0 };

            configs.Add(new MonitorConfigFile
            {
                Monitor = monitor,
                Width = width,
                Height = height,
                RefreshHz = refresh,
                X = position?.PositionX ?? 0,
                Y = position?.PositionY ?? 0,
                Primary = isPrimary,
                Enabled = true,
                HdrEnabled = monitor.HdrSupported == true ? monitor.HdrEnabled : null,
            });
        }

        if (configs.Count == 0)
        {
            return null;
        }

        var profile = new MonitorProfileFile
        {
            Version = 3,
            Monitors = configs,
        };

        MonitorProfileNormalizer.Normalize(profile);
        return profile;
    }

    private void BackupLegacy(string path)
    {
        var backupDir = Path.Combine(_store.ProfilesDirectory, "legacy-backup");
        Directory.CreateDirectory(backupDir);
        var destination = Path.Combine(backupDir, Path.GetFileName(path));
        File.Copy(path, destination, overwrite: true);
    }
}
