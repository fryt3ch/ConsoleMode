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
    private async Task RefreshAudioDevicesAsync()
    {
        if (_refreshingAudio || _isClosed || AudioOutputCombo.IsDropDownOpen)
        {
            return;
        }

        _refreshingAudio = true;
        _lastAudioRefreshTick = Environment.TickCount64;

        try
        {
            var devices = await Task.Run(_audio.GetDevices);
            if (_isClosed || AudioOutputCombo.IsDropDownOpen)
            {
                return;
            }

            if (SameAudioDevices(_audioDevices, devices))
            {
                return;
            }

            var target = AudioOutputCombo.SelectedItem as AudioDeviceOption;
            var blacklist = _audioChoices
                .Where(choice => choice.IsBlacklisted)
                .Select(choice => new AudioEndpointRef { Id = choice.Id, Name = choice.Name })
                .ToList();

            _audioDevices = devices.ToList();
            BuildAudioLists(_audioDevices, target?.Id, blacklist, target?.Name);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to enumerate audio devices", ex);
        }
        finally
        {
            _refreshingAudio = false;
        }
    }

    private static bool SameAudioDevices(
        IReadOnlyList<AudioDeviceInfo> left,
        IReadOnlyList<AudioDeviceInfo> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Id, right[i].Id, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left[i].Name, right[i].Name, StringComparison.Ordinal) ||
                left[i].State != right[i].State ||
                left[i].IsDefault != right[i].IsDefault)
            {
                return false;
            }
        }

        return true;
    }

    private void BuildAudioLists(
        IReadOnlyList<AudioDeviceInfo> devices,
        string? targetId,
        IReadOnlyList<AudioEndpointRef>? blacklist,
        string? targetNameFallback = null)
    {
        var built = AudioOptionBuilder.Build(devices, targetId, blacklist, targetNameFallback);
        var options = built.Options;
        var choices = built.Choices;

        var editorOffset = ProfileEditorScroll.Offset;
        var audioOffset = AudioBlacklistScroll.Offset;

        _suppressAudioEvents = true;
        try
        {
            if (SameAudioOptions(_audioOptions, options))
            {
                AudioOutputCombo.SelectedItem = _audioOptions.FirstOrDefault(option =>
                    string.Equals(option.Id, targetId, StringComparison.OrdinalIgnoreCase)) ??
                    _audioOptions.FirstOrDefault();
            }
            else
            {
                _audioOptions = options;
                AudioOutputCombo.ItemsSource = options;
                AudioOutputCombo.SelectedItem = options.FirstOrDefault(option =>
                    string.Equals(option.Id, targetId, StringComparison.OrdinalIgnoreCase)) ?? options[0];
            }

            if (SameAudioChoices(_audioChoices, choices))
            {
                foreach (var choice in _audioChoices)
                {
                    choice.IsBlacklisted = built.BlacklistedIds.Contains(choice.Id);
                }
            }
            else
            {
                _audioChoices = choices;
                AudioBlacklistList.ItemsSource = choices;
            }
        }
        finally
        {
            _suppressAudioEvents = false;
        }

        UpdateAudioEnabled();
        RestoreEditorScroll(editorOffset, audioOffset);
    }

    private static bool SameAudioOptions(
        IReadOnlyList<AudioDeviceOption> left,
        IReadOnlyList<AudioDeviceOption> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Id, right[i].Id, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left[i].DisplayName, right[i].DisplayName, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameAudioChoices(
        IReadOnlyList<AudioDeviceChoice> left,
        IReadOnlyList<AudioDeviceChoice> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Id, right[i].Id, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left[i].DisplayName, right[i].DisplayName, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private void RestoreEditorScroll(Vector editorOffset, Vector audioOffset)
    {
        if (editorOffset != default)
        {
            Dispatcher.UIThread.Post(
                () => ProfileEditorScroll.Offset = editorOffset,
                DispatcherPriority.Background);
        }

        if (audioOffset != default)
        {
            Dispatcher.UIThread.Post(
                () => AudioBlacklistScroll.Offset = audioOffset,
                DispatcherPriority.Background);
        }
    }

    private void AudioOutputCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressAudioEvents)
        {
            return;
        }

        if (AudioOutputCombo.SelectedItem is AudioDeviceOption selected &&
            selected.Id.Length > 0)
        {
            var choice = _audioChoices.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, selected.Id, StringComparison.OrdinalIgnoreCase));

            if (choice is { IsBlacklisted: true })
            {
                choice.IsBlacklisted = false;
            }
        }

        UpdateAudioEnabled();
        MarkEditorDirty();
    }

    private void UpdateAudioEnabled()
    {
        var target = AudioOutputCombo.SelectedItem as AudioDeviceOption;
        AudioBlacklistPanel.IsEnabled =
            target is not null &&
            !string.Equals(target.Id, AudioOptionBuilder.NoAudioDeviceId, StringComparison.Ordinal);
    }

}
