using ConsoleMode.Core;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Infrastructure;

namespace ConsoleMode.Engine;

internal sealed class GameProfileTracker
{
    private readonly ProfileStore _profiles;
    private readonly RuleIndex _ruleIndex = new();

    private string? _activeGameProfile;
    private string? _activeGameProfileName;
    private string? _activeGameKey;

    public GameProfileTracker(ProfileStore profiles)
    {
        _profiles = profiles;
    }

    public string? GameProfileName => _activeGameProfileName;
    public string? GameKey => _activeGameKey;

    public void UpdateRules(IEnumerable<KeyValuePair<string, string>> rules) => _ruleIndex.Update(rules);

    public void Reset()
    {
        _activeGameProfile = null;
        _activeGameProfileName = null;
        _activeGameKey = null;
    }

    public async Task<bool> UpdateAsync(
        AppSettings settings,
        ILauncherProvider launcher,
        EngineMode mode,
        CancellationToken cancellationToken)
    {
        if (mode != EngineMode.Console)
        {
            if (_activeGameProfile is not null)
            {
                Reset();
                return true;
            }

            return false;
        }

        var target = GetActiveGameTarget(settings, launcher);

        if (target is not null)
        {
            if (string.Equals(_activeGameKey, target.Value.Key, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.Equals(_activeGameProfile, target.Value.Profile, StringComparison.OrdinalIgnoreCase))
            {
                _activeGameKey = target.Value.Key;
                return true;
            }

            var profileName = ProfileDisplayName(target.Value.Profile);

            if (!_profiles.Exists(target.Value.Profile))
            {
                AppLogger.Warn($"Game profile not found: {profileName}");
                _activeGameProfile = target.Value.Profile;
                _activeGameProfileName = profileName;
                _activeGameKey = target.Value.Key;
                return true;
            }

            AppLogger.Info($"Game detected: {target.Value.Key} - applying profile {profileName}.");
            if (!_profiles.TryApply(target.Value.Profile, out var gameProfileError))
            {
                AppLogger.Warn($"Failed to apply game profile '{profileName}': {gameProfileError}");
            }

            await DelayAsync(1000, cancellationToken).ConfigureAwait(false);
            _activeGameProfile = target.Value.Profile;
            _activeGameProfileName = profileName;
            _activeGameKey = target.Value.Key;
            return true;
        }

        if (_activeGameProfile is not null)
        {
            var consoleProfileName = ProfileDisplayName(settings.ConsoleMode);
            AppLogger.Info($"Game exited - restoring profile {consoleProfileName}.");
            if (!_profiles.TryApply(settings.ConsoleMode, out var restoreError))
            {
                AppLogger.Warn($"Failed to restore console profile '{consoleProfileName}': {restoreError}");
            }

            await DelayAsync(1000, cancellationToken).ConfigureAwait(false);
            Reset();
            return true;
        }

        return false;
    }

    private GameRuleTarget? GetActiveGameTarget(AppSettings settings, ILauncherProvider launcher)
    {
        var launcherKey = launcher.GetRunningGameKey(settings);
        return _ruleIndex.Resolve(launcherKey, ProcessProbe.IsProcessRunning);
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
