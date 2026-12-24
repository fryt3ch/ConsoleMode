using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Features.Tv;

namespace ConsoleMode.Engine;

internal sealed class ModeTransitionCoordinator
{
    private readonly ProfileStore _profiles;
    private readonly TvController _tv;
    private readonly AudioSessionService _audio;

    private DisplayProfileFile? _desktopProfileSnapshot;
    private bool _consoleProfileMissingWarned;

    public ModeTransitionCoordinator(ProfileStore profiles, TvController tv, AudioSessionService audio)
    {
        _profiles = profiles;
        _tv = tv;
        _audio = audio;
    }

    public void Reset()
    {
        _desktopProfileSnapshot = null;
        _consoleProfileMissingWarned = false;
    }

    public void ResetConsoleProfileWarning() => _consoleProfileMissingWarned = false;

    public async Task<bool> EnterConsoleAsync(
        AppSettings settings,
        ILauncherProvider launcher,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.ConsoleMode))
        {
            if (!_consoleProfileMissingWarned)
            {
                _consoleProfileMissingWarned = true;
                AppLogger.Warn("Console Mode is blocked: no console profile is assigned. Select one on the Profiles tab.");
            }

            return false;
        }

        _consoleProfileMissingWarned = false;

        if (!_profiles.Exists(settings.ConsoleMode))
        {
            AppLogger.Warn(
                $"Console mode profile not found: {ProfileDisplayName(settings.ConsoleMode)}. Create it on the Profiles tab.");
            return false;
        }

        if (launcher.RequiresFrontend(settings) && !launcher.IsRunning(settings))
        {
            AppLogger.Warn(
                $"{launcher.DisplayName} is not running - Console Mode blocked (require {launcher.DisplayName}).");
            return false;
        }

        var desktopRefreshed = _profiles.RefreshDesktopProfile(settings, out var desktopSnapshot);
        if (desktopSnapshot is not null)
        {
            _desktopProfileSnapshot = desktopSnapshot;
        }

        if (!desktopRefreshed && !_profiles.Exists(ProfileStore.DesktopProfileId))
        {
            AppLogger.Warn(
                "Console Mode is blocked: the current desktop layout could not be saved and no Desktop profile exists.");
            return false;
        }

        _audio.BeginSession();
        await _tv.TurnOnForConsoleAsync(settings, cancellationToken).ConfigureAwait(false);

        var consoleProfileName = ProfileDisplayName(settings.ConsoleMode);
        AppLogger.Info($"Applying profile: {consoleProfileName}");
        if (!_profiles.TryApply(settings.ConsoleMode, out var consoleProfileError))
        {
            AppLogger.Warn($"Failed to apply console profile '{consoleProfileName}': {consoleProfileError}");
            return false;
        }

        await DelayAsync(1000, cancellationToken).ConfigureAwait(false);

        AppLogger.Info($"Launching {launcher.DisplayName}...");
        launcher.EnterConsoleMode(settings);
        return true;
    }

    public async Task EnterDesktopAsync(
        AppSettings settings,
        ILauncherProvider launcher,
        CancellationToken cancellationToken)
    {
        launcher.ExitConsoleMode(settings);
        await _tv.RestoreDesktopAsync(settings).ConfigureAwait(false);

        var desktopProfileName = ProfileDisplayName(settings.DesktopMode);
        AppLogger.Info($"Applying profile: {desktopProfileName}");
        var desktopApplied = _profiles.TryApply(settings.DesktopMode, out var desktopProfileError);

        if (!desktopApplied && _desktopProfileSnapshot is not null)
        {
            AppLogger.Warn(
                $"Desktop profile '{desktopProfileName}' is unavailable ({desktopProfileError}) - restoring from the last captured layout.");
            if (_profiles.TryRestoreDesktopProfile(_desktopProfileSnapshot, out var restoreError))
            {
                desktopApplied = true;
            }
            else
            {
                desktopProfileError = restoreError;
            }
        }

        if (!desktopApplied)
        {
            AppLogger.Warn($"Failed to apply desktop profile '{desktopProfileName}': {desktopProfileError}");
        }

        _audio.EndSession();
        await DelayAsync(1000, cancellationToken).ConfigureAwait(false);
    }

    private string ProfileDisplayName(string reference) =>
        _profiles.GetDisplayName(reference) ?? reference;

    private static async Task DelayAsync(int milliseconds, CancellationToken cancellationToken)
    {
        if (milliseconds <= 0)
        {
            return;
        }

        await Task.Delay(milliseconds, cancellationToken).ConfigureAwait(false);
    }
}
