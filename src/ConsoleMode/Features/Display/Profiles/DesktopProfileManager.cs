using System.Text.Json;
using ConsoleMode.Features.Display.Desktop;

namespace ConsoleMode.Features.Display.Profiles;

internal sealed class DesktopProfileManager
{
    private readonly ProfileStore _store;
    private readonly object _desktopWriteGate = new();
    private FileStream? _desktopLock;

    public DesktopProfileManager(ProfileStore store)
    {
        _store = store;
    }

    public bool EnsureDesktopProfile(AppSettings settings)
    {
        _store.Index.EnsureDirectory();
        var changed = false;
        var desktopPath = _store.GetPath(ProfileStore.DesktopProfileId);

        if (!File.Exists(desktopPath))
        {
            if (!TryMigrateLegacyDesktop(settings))
            {
                if (DesktopLayoutService.TryCapture(out var profile, out var error) && profile is not null)
                {
                    profile.Name = "Desktop";
                    profile.CreatedUtc = DateTime.UtcNow;
                    WriteDesktopProfile(profile);
                    AppLogger.Info("Created default 'Desktop' display profile.");
                }
                else
                {
                    AppLogger.Warn($"Failed to create default 'Desktop' display profile: {error}");
                }
            }

            changed = true;
        }

        if (!string.Equals(settings.DesktopMode, ProfileStore.DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            settings.DesktopMode = ProfileStore.DesktopProfileId;
            changed = true;
        }

        return changed;
    }

    public bool RefreshDesktopProfile(AppSettings settings, out DisplayProfileFile? profile)
    {
        profile = null;
        _store.Index.EnsureDirectory();

        var path = _store.GetPath(ProfileStore.DesktopProfileId);

        if (!DesktopLayoutService.TryCapture(out var current, out var error) || current is null)
        {
            AppLogger.Warn($"Failed to capture current display configuration for Desktop profile: {error}");

            if (File.Exists(path) &&
                ProfileFileRepository.TryReadFile(path, out var saved, out _) &&
                saved is not null)
            {
                profile = saved;
            }

            return false;
        }

        if (File.Exists(path) &&
            ProfileFileRepository.TryReadFile(path, out var existing, out _) &&
            existing is not null)
        {
            if (AreEquivalent(existing, current))
            {
                AppLogger.Info("Desktop profile is already up to date.");
                EnsureDesktopReference(settings);
                profile = current;
                return true;
            }

            current.Name = string.IsNullOrWhiteSpace(existing.Name) ? "Desktop" : existing.Name;
        }
        else
        {
            current.Name = "Desktop";
        }

        current.CreatedUtc = DateTime.UtcNow;
        WriteDesktopProfile(current);
        EnsureDesktopReference(settings);
        profile = current;
        AppLogger.Info("Updated Desktop profile from the current display configuration.");
        return true;
    }

    public bool TryRestoreDesktopProfile(DisplayProfileFile profile, out string? error)
    {
        error = null;

        try
        {
            WriteDesktopProfile(profile);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to restore Desktop profile file", ex);
            error = "ProfileSaveFailed";
            return false;
        }

        return _store.TryApply(ProfileStore.DesktopProfileId, out error);
    }

    public bool ApplyDesktopIfNeeded(out string? error)
    {
        error = null;

        if (!_store.Exists(ProfileStore.DesktopProfileId))
        {
            error = "ProfileNotFound";
            return false;
        }

        if (DesktopLayoutService.TryCapture(out var current, out _) &&
            current is not null &&
            ProfileFileRepository.TryReadFile(
                _store.GetPath(ProfileStore.DesktopProfileId),
                out var saved,
                out _) &&
            saved is not null &&
            AreEquivalent(saved, current))
        {
            AppLogger.Info("Current display layout already matches the Desktop profile.");
            return true;
        }

        return _store.TryApply(ProfileStore.DesktopProfileId, out error);
    }

    public void LockDesktopProfile()
    {
        lock (_desktopWriteGate)
        {
            if (_desktopLock is not null)
            {
                return;
            }

            var path = _store.GetPath(ProfileStore.DesktopProfileId);
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                _desktopLock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                AppLogger.Info("Desktop profile is locked.");
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to lock Desktop profile: {ex.Message}");
            }
        }
    }

    public void UnlockDesktopProfile()
    {
        lock (_desktopWriteGate)
        {
            _desktopLock?.Dispose();
            _desktopLock = null;
        }
    }

    private bool TryMigrateLegacyDesktop(AppSettings settings)
    {
        var legacy = _store.Index.GetEntries().FirstOrDefault(entry =>
            !string.Equals(entry.Id, ProfileStore.DesktopProfileId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(entry.Name, "Desktop", StringComparison.OrdinalIgnoreCase));

        if (legacy is null)
        {
            return false;
        }

        if (!ProfileFileRepository.TryReadFile(legacy.Path, out var profile, out _) || profile is null)
        {
            return false;
        }

        profile.Name = "Desktop";
        profile.CreatedUtc = DateTime.UtcNow;
        WriteDesktopProfile(profile);

        RemapProfileReferences(settings, legacy.Id, ProfileStore.DesktopProfileId);

        try
        {
            File.Delete(legacy.Path);
            _store.InvalidateSummaryCache();
            AppLogger.Info($"Migrated legacy 'Desktop' profile to '{ProfileStore.DesktopProfileId}.json'.");
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Failed to remove legacy 'Desktop' profile '{legacy.Path}': {ex.Message}");
        }

        return true;
    }

    private static void RemapProfileReferences(AppSettings settings, string oldId, string newId)
    {
        if (string.Equals(settings.DesktopMode, oldId, StringComparison.OrdinalIgnoreCase))
        {
            settings.DesktopMode = newId;
        }

        if (string.Equals(settings.ConsoleMode, oldId, StringComparison.OrdinalIgnoreCase))
        {
            settings.ConsoleMode = newId;
        }

        if (settings.GameProfiles is null)
        {
            return;
        }

        foreach (var key in settings.GameProfiles.Keys.ToList())
        {
            if (string.Equals(settings.GameProfiles[key], oldId, StringComparison.OrdinalIgnoreCase))
            {
                settings.GameProfiles[key] = newId;
            }
        }
    }

    private static void EnsureDesktopReference(AppSettings settings)
    {
        if (!string.Equals(settings.DesktopMode, ProfileStore.DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            settings.DesktopMode = ProfileStore.DesktopProfileId;
        }
    }

    private static bool AreEquivalent(DisplayProfileFile left, DisplayProfileFile right)
    {
        return string.Equals(
            SerializeComparable(left),
            SerializeComparable(right),
            StringComparison.Ordinal);
    }

    private static string SerializeComparable(DisplayProfileFile profile)
    {
        var copy = new DisplayProfileFile
        {
            Version = profile.Version,
            Name = string.Empty,
            CreatedUtc = default,
            Paths = profile.Paths,
            Modes = profile.Modes,
        };

        return JsonSerializer.Serialize(copy, AppJsonContext.Default.DisplayProfileFile);
    }

    private void WriteDesktopProfile(DisplayProfileFile profile)
    {
        lock (_desktopWriteGate)
        {
            var hadLock = _desktopLock is not null;

            if (hadLock)
            {
                _desktopLock!.Dispose();
                _desktopLock = null;
            }

            try
            {
                ProfileFileRepository.WriteProfileFile(_store.GetPath(ProfileStore.DesktopProfileId), profile);
                _store.InvalidateSummaryCache();
            }
            finally
            {
                if (hadLock)
                {
                    ReacquireDesktopLock();
                }
            }
        }
    }

    private void ReacquireDesktopLock()
    {
        try
        {
            _desktopLock = new FileStream(
                _store.GetPath(ProfileStore.DesktopProfileId),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
        }
        catch (Exception ex)
        {
            _desktopLock = null;
            AppLogger.Warn($"Failed to re-lock Desktop profile: {ex.Message}");
        }
    }
}
