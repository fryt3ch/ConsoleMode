using ConsoleMode.Features.Display.Desktop;
using ConsoleMode.Features.Display.Monitors;

namespace ConsoleMode.Features.Display.Profiles;

public sealed class ProfileStore
{
    public const string DesktopProfileId = "Desktop";

    private readonly ProfileIndex _index;
    private readonly ProfileSummaryFormatter _summaryFormatter;
    private readonly DesktopProfileManager _desktopManager;
    private readonly LegacyProfileMigrator _legacyMigrator;
    private readonly AudioSessionService _audio;

    public ProfileStore(string? profilesDirectory = null, AudioSessionService? audio = null)
    {
        ProfilesDirectory = profilesDirectory ?? AppPaths.ProfilesDir;
        _index = new ProfileIndex(ProfilesDirectory);
        _summaryFormatter = new ProfileSummaryFormatter();
        _desktopManager = new DesktopProfileManager(this);
        _legacyMigrator = new LegacyProfileMigrator(this);
        _audio = audio ?? new AudioSessionService();
    }

    internal string ProfilesDirectory { get; }
    internal ProfileIndex Index => _index;

    internal string GetPath(string name) => _index.GetPath(name);

    public void EnsureDirectory() => _index.EnsureDirectory();

    public bool EnsureDesktopProfile(AppSettings settings) => _desktopManager.EnsureDesktopProfile(settings);

    public bool RefreshDesktopProfile(AppSettings settings, out DisplayProfileFile? profile) =>
        _desktopManager.RefreshDesktopProfile(settings, out profile);

    public bool TryRestoreDesktopProfile(DisplayProfileFile profile, out string? error) =>
        _desktopManager.TryRestoreDesktopProfile(profile, out error);

    public bool ApplyDesktopIfNeeded(out string? error) => _desktopManager.ApplyDesktopIfNeeded(out error);

    public void LockDesktopProfile() => _desktopManager.LockDesktopProfile();

    public void UnlockDesktopProfile() => _desktopManager.UnlockDesktopProfile();

    public bool NormalizeSettingsReferences(AppSettings settings)
    {
        var changed = false;

        var consoleId = ResolveId(settings.ConsoleMode);
        if (consoleId is not null &&
            string.Equals(consoleId, DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            settings.ConsoleMode = string.Empty;
            changed = true;
        }
        else if (consoleId is not null &&
                 !string.Equals(settings.ConsoleMode, consoleId, StringComparison.OrdinalIgnoreCase))
        {
            settings.ConsoleMode = consoleId;
            changed = true;
        }

        var desktopId = ResolveId(settings.DesktopMode);
        if (desktopId is not null &&
            !string.Equals(settings.DesktopMode, desktopId, StringComparison.OrdinalIgnoreCase))
        {
            settings.DesktopMode = desktopId;
            changed = true;
        }

        if (settings.GameProfiles is not null)
        {
            foreach (var key in settings.GameProfiles.Keys.ToList())
            {
                var value = settings.GameProfiles[key];
                var id = ResolveId(value);
                if (id is not null && !string.Equals(value, id, StringComparison.OrdinalIgnoreCase))
                {
                    settings.GameProfiles[key] = id;
                    changed = true;
                }
            }
        }

        return changed;
    }

    public string? ResolveId(string? reference)
    {
        return _index.TryResolve(reference, out var entry) ? entry.Id : null;
    }

    public string? GetDisplayName(string? reference)
    {
        if (_index.TryResolve(reference, out var entry))
        {
            return entry.Name;
        }

        return string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
    }

    public bool Exists(string? name) => _index.TryResolve(name, out _);

    public bool TrySave(
        string? editingId,
        string? rawName,
        MonitorProfileFile draft,
        out string? savedId,
        out string? errorKey)
    {
        savedId = null;
        errorKey = null;

        if (!ProfileNameRules.TryNormalize(rawName, out var name, out errorKey))
        {
            return false;
        }

        if (string.Equals(name, DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            errorKey = "ProfileNameReserved";
            return false;
        }

        var resolvedEditing = string.IsNullOrWhiteSpace(editingId) ? null : ResolveId(editingId);
        if (string.Equals(resolvedEditing, DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            errorKey = "ProfileManagedByApp";
            return false;
        }

        if (_index.NameExists(name, resolvedEditing))
        {
            errorKey = "ProfileExists";
            return false;
        }

        MonitorProfileNormalizer.Normalize(draft);

        if (draft.Monitors.Count == 0 || !draft.Monitors.Any(monitor => monitor.Enabled))
        {
            errorKey = "NoEnabledDisplays";
            return false;
        }

        try
        {
            _index.EnsureDirectory();

            string id;
            if (resolvedEditing is not null)
            {
                id = resolvedEditing;
            }
            else
            {
                do
                {
                    id = Guid.NewGuid().ToString("N");
                }
                while (File.Exists(_index.GetPath(id)));
            }

            draft.Name = name;
            if (draft.CreatedUtc == default)
            {
                draft.CreatedUtc = DateTime.UtcNow;
            }

            ProfileFileRepository.WriteMonitorProfileFile(_index.GetPath(id), draft);
            InvalidateSummaryCache();
            savedId = id;
            AppLogger.Info($"Saved display profile '{name}'.");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to save display profile '{name}'", ex);
            errorKey = "ProfileSaveFailed";
            return false;
        }
    }

    public bool TryGetMonitorProfile(string? reference, out MonitorProfileFile? profile)
    {
        profile = null;

        if (!_index.TryResolve(reference, out var entry) ||
            string.Equals(entry.Id, DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return ProfileFileRepository.TryReadMonitorFile(entry.Path, out profile, out _) && profile is not null;
    }

    public bool TryApply(string name, out string? errorKey)
    {
        errorKey = null;

        if (!_index.TryResolve(name, out var entry))
        {
            errorKey = "ProfileNotFound";
            return false;
        }

        if (string.Equals(entry.Id, DesktopProfileId, StringComparison.OrdinalIgnoreCase))
        {
            if (!ProfileFileRepository.TryReadFile(entry.Path, out var desktopProfile, out errorKey) ||
                desktopProfile is null)
            {
                return false;
            }

            if (!DesktopLayoutService.TryApply(desktopProfile, out var desktopError))
            {
                AppLogger.Warn($"Failed to apply display profile '{entry.Name}': {desktopError}");
                errorKey = "ProfileApplyFailed";
                return false;
            }

            AppLogger.Info($"Applied display profile '{entry.Name}'.");
            return true;
        }

        if (!ProfileFileRepository.TryReadMonitorFile(entry.Path, out var profile, out errorKey) ||
            profile is null)
        {
            return false;
        }

        if (!TryApplyMonitorProfile(profile, out errorKey))
        {
            return false;
        }

        AppLogger.Info($"Applied display profile '{entry.Name}'.");
        return true;
    }

    public bool TryApplyDraft(MonitorProfileFile profile, out string? errorKey)
    {
        errorKey = null;

        if (!TryApplyMonitorProfile(profile, out errorKey))
        {
            return false;
        }

        AppLogger.Info($"Applied display profile '{profile.Name}'.");
        return true;
    }

    private bool TryApplyMonitorProfile(MonitorProfileFile profile, out string? errorKey)
    {
        errorKey = null;

        if (!MonitorLayoutApplier.TryApply(profile, out var error))
        {
            AppLogger.Warn($"Failed to apply display profile '{profile.Name}': {error}");
            errorKey = error == "MonitorNotConnected" ? "MonitorNotConnected" : "ProfileApplyFailed";
            return false;
        }

        _audio.ApplyProfile(profile.AudioDevice, profile.AudioBlacklist);
        return true;
    }

    public bool TryDelete(string reference, out string? errorKey)
    {
        errorKey = null;

        if (!_index.TryResolve(reference, out var entry))
        {
            errorKey = "ProfileNotFound";
            return false;
        }

        try
        {
            File.Delete(entry.Path);
            InvalidateSummaryCache();
            AppLogger.Info($"Deleted display profile '{entry.Name}'.");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to delete display profile '{entry.Name}'", ex);
            errorKey = "ProfileDeleteFailed";
            return false;
        }
    }

    public ProfileSnapshot CaptureSnapshot()
    {
        _summaryFormatter.EnsureLanguage();

        var entries = _index.GetEntries();
        var byId = new Dictionary<string, ProfileSnapshotEntry>(StringComparer.OrdinalIgnoreCase);
        var nameToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            byId[entry.Id] = new ProfileSnapshotEntry(
                entry.Id,
                entry.Name,
                _summaryFormatter.GetCachedSummary(entry.Path));
            nameToId.TryAdd(entry.Name, entry.Id);
        }

        return new ProfileSnapshot(byId, nameToId);
    }

    public void InvalidateSummaryCache()
    {
        _summaryFormatter.Invalidate();
        _index.Invalidate();
    }

    public int MigrateLegacyProfiles() => _legacyMigrator.MigrateLegacyProfiles();
}
