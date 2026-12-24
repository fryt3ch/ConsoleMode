using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Monitors;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Features.Launchers;
using ConsoleMode.Infrastructure;
using ConsoleMode.Localization;
using ConsoleMode.UI;
using ConsoleMode.UI.Dialogs;
using ConsoleMode.UI.Settings;

namespace ConsoleMode.UI.Views;

public sealed partial class SettingsWindow : Window
{
    private static bool IsDue(long lastTick, TimeSpan interval) =>
        lastTick == 0 || Environment.TickCount64 - lastTick >= (long)interval.TotalMilliseconds;

    private void RefreshActiveTab(bool force)
    {
        if (_isClosed || !_sessionActive)
        {
            return;
        }

        if (!force)
        {
            UpdateGamepadStatus();
        }

        if (Tabs.SelectedItem == GeneralTab)
        {
            if (force || IsDue(_lastProfilesRefreshTick, ProfilesRefreshInterval))
            {
                _ = RefreshProfilesAsync();
            }

            var playniteDetection = force ||
                string.Equals(LauncherRegistry.Normalize(_working.Launcher), LauncherIds.Playnite, StringComparison.Ordinal);
            if (playniteDetection && (force || IsDue(_lastPlayniteDetectionTick, PlayniteDetectionInterval)))
            {
                SchedulePlayniteDetection(debounce: false);
            }
        }
        else if (Tabs.SelectedItem == ProfilesTab)
        {
            if (force || IsDue(_lastProfileListRefreshTick, ProfileListRefreshInterval))
            {
                _ = RefreshProfileListAsync();
            }

            if (force || IsDue(_lastAudioRefreshTick, AudioRefreshInterval))
            {
                _ = RefreshAudioDevicesAsync();
            }

            if (force || IsDue(_lastMonitorsRefreshTick, MonitorsRefreshInterval))
            {
                _ = RefreshMonitorsAsync();
            }
        }
        else if (Tabs.SelectedItem == GamesTab)
        {
            if (force || IsDue(_lastProfilesRefreshTick, ProfilesRefreshInterval))
            {
                _ = RefreshProfilesAsync();
            }

            if (force || IsDue(_lastGamesRefreshTick, GamesRefreshInterval))
            {
                _ = RefreshGamesAsync();
            }
        }
    }

    private void RefreshTimer_Tick() => RefreshActiveTab(force: false);

    private void RefreshProfiles()
    {
        _ = RefreshProfilesAsync();
    }

    private async Task RefreshProfilesAsync()
    {
        if (_refreshingProfiles || _isClosed)
        {
            return;
        }

        _refreshingProfiles = true;
        _lastProfilesRefreshTick = Environment.TickCount64;
        var previousSuppressAutoSave = _suppressAutoSave;
        _suppressAutoSave = true;

        try
        {
            var snapshot = await Task.Run(_profiles.CaptureSnapshot).ConfigureAwait(true);
            if (_isClosed)
            {
                return;
            }

            _profileSnapshot = snapshot;
            UpdateProfileCombo(RuleProfileCombo, snapshot);
            UpdateComboProfileTooltip(RuleProfileCombo, string.Empty, snapshot);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to refresh display profiles", ex);
        }
        finally
        {
            _suppressAutoSave = previousSuppressAutoSave;
            _refreshingProfiles = false;
        }
    }

}
