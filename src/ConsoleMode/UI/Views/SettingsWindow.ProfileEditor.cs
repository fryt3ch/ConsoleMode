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
    private void MarkEditorDirty()
    {
        if (_suppressEditorEvents)
        {
            return;
        }

        _editorDirty = true;
    }

    private async Task RefreshMonitorsAsync()
    {
        if (_refreshingMonitors || _isClosed)
        {
            return;
        }

        _refreshingMonitors = true;
        _lastMonitorsRefreshTick = Environment.TickCount64;

        try
        {
            var monitors = await Task.Run(MonitorCatalog.GetMonitors);
            if (_isClosed)
            {
                return;
            }

            _monitors = monitors.ToList();
            LayoutEditor.SetMonitors(_monitors);

            if (!_layoutInitialized && _monitors.Count > 0)
            {
                _layoutInitialized = true;
                var draft = await Task.Run(() =>
                    MonitorLayoutCapture.TryCaptureCurrent(out var current) ? current : null).ConfigureAwait(true);
                if (_isClosed)
                {
                    return;
                }

                if (draft is not null)
                {
                    LayoutEditor.LoadProfile(draft);
                }
                else
                {
                    LayoutEditor.Clear();
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to enumerate displays", ex);
        }
        finally
        {
            _refreshingMonitors = false;
        }
    }

    private void LoadProfileIntoEditor(string id, bool asCopy)
    {
        if (!_profiles.TryGetMonitorProfile(id, out var profile) || profile is null)
        {
            SetStatus(Localizer.Get("ProfileReadFailed"), isError: true);
            return;
        }

        _suppressEditorEvents = true;
        try
        {
            var name = profile.Name;
            if (asCopy)
            {
                name = BuildCopyName(name);
            }

            ProfileNameBox.Text = name;
            LayoutEditor.LoadProfile(profile);
            BuildAudioLists(
                _audioDevices,
                profile.AudioDevice?.Id,
                profile.AudioBlacklist,
                profile.AudioDevice?.Name);
        }
        finally
        {
            _suppressEditorEvents = false;
        }

        _editingId = asCopy ? null : id;
        _editorDirty = asCopy;
        _layoutInitialized = true;

        if (asCopy)
        {
            _suppressProfileSelection = true;
            ProfilesList.SelectedItem = null;
            _suppressProfileSelection = false;
        }

        UpdateProfileActions();
    }

    private void ClearEditor()
    {
        _suppressEditorEvents = true;
        try
        {
            ProfileNameBox.Text = string.Empty;
            LayoutEditor.LoadCurrent();
            BuildAudioLists(_audioDevices, null, null);
        }
        finally
        {
            _suppressEditorEvents = false;
        }

        _editingId = null;
        _editorDirty = false;
        _layoutInitialized = _monitors.Count > 0;

        _suppressProfileSelection = true;
        ProfilesList.SelectedItem = null;
        _suppressProfileSelection = false;

        UpdateProfileActions();
    }

    private string BuildCopyName(string name)
    {
        var baseName = string.IsNullOrWhiteSpace(name) ? "Profile" : name;
        var candidate = Localizer.Format("ProfileCopyName", baseName);
        var index = 2;

        while (_profiles.Exists(candidate))
        {
            candidate = Localizer.Format("ProfileCopyNameNumbered", baseName, index);
            index++;
        }

        return candidate;
    }

    private bool TryBuildProfileFromEditor(out MonitorProfileFile profile, out string error)
    {
        profile = new MonitorProfileFile();
        error = string.Empty;

        if (!LayoutEditor.TryBuild(out var monitors, out var layoutError))
        {
            error = layoutError;
            return false;
        }

        profile = ProfileDraftComposer.Compose(
            ProfileNameBox.Text ?? string.Empty,
            monitors,
            AudioOutputCombo.SelectedItem as AudioDeviceOption,
            _audioChoices);
        return true;
    }

    private bool TrySaveCurrentProfile(out string? savedId)
    {
        savedId = null;

        if (!TryBuildProfileFromEditor(out var draft, out var buildError))
        {
            SetStatus(buildError, isError: true);
            return false;
        }

        if (!_profiles.TrySave(_editingId, ProfileNameBox.Text, draft, out savedId, out var errorKey))
        {
            SetStatus(Localizer.Get(errorKey ?? "ProfileSaveFailed"), isError: true);
            return false;
        }

        _editingId = savedId;
        _editorDirty = false;

        RefreshProfileList(savedId);
        RefreshProfiles();
        RebuildRulesList();

        return true;
    }

}
