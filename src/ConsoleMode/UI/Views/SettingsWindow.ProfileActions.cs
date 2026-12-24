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
    private async void ApplyProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_applyingDisplayDraft)
        {
            return;
        }

        if (!TryBuildProfileFromEditor(out var profile, out var buildError))
        {
            SetStatus(buildError, isError: true);
            return;
        }

        _applyingDisplayDraft = true;
        if (ApplyProfileButton is not null)
        {
            ApplyProfileButton.IsEnabled = false;
        }

        try
        {
            MonitorProfileFile? previousDisplay = null;
            AudioEndpointRef? previousAudio = null;
            string? errorKey = null;

            var success = await Task.Run(() =>
            {
                if (!MonitorLayoutCapture.TryCaptureCurrent(out var captured) || captured is null)
                {
                    errorKey = "ProfileCaptureFailed";
                    return false;
                }

                previousDisplay = captured;
                previousAudio = _audio.GetDefaultOutput();

                if (_profiles.TryApplyDraft(profile, out var applyError))
                {
                    return true;
                }

                errorKey = applyError;
                return false;
            });

            if (!success)
            {
                SetStatus(Localizer.Get(MapApplyErrorKey(errorKey)), isError: true);
                return;
            }

            if (_isClosed)
            {
                await Task.Run(() => RevertTemporaryDisplayChange(previousDisplay, previousAudio));
                return;
            }

            var dialog = new DisplayApplyConfirmationWindow(TimeSpan.FromSeconds(10));
            var confirmed = await dialog.ShowDialog<bool>(this);

            if (confirmed)
            {
                SetStatus(Localizer.Get("ProfileApplied"), isError: false);
                return;
            }

            var reverted = await Task.Run(() => RevertTemporaryDisplayChange(previousDisplay, previousAudio));

            if (!_isClosed)
            {
                SetStatus(
                    Localizer.Get(reverted ? "ProfileReverted" : "ProfileRevertFailed"),
                    isError: !reverted,
                    duration: reverted ? TimeSpan.FromSeconds(5) : null);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to apply or revert the display profile", ex);

            if (!_isClosed)
            {
                SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            }
        }
        finally
        {
            if (ApplyProfileButton is not null)
            {
                ApplyProfileButton.IsEnabled = true;
            }

            _applyingDisplayDraft = false;
        }
    }

    private static string MapApplyErrorKey(string? errorKey) => errorKey switch
    {
        "MonitorNotConnected" => "MonitorNotConnected",
        "ProfileCaptureFailed" => "ProfileCaptureFailed",
        _ => "ProfileApplyFailed",
    };

    private bool RevertTemporaryDisplayChange(
        MonitorProfileFile? previousDisplay,
        AudioEndpointRef? previousAudio)
    {
        var success = true;

        _audio.ClearPending();

        if (previousDisplay is null)
        {
            success = false;
            AppLogger.Warn("Cannot revert the temporary display configuration: the previous layout was not captured.");
        }
        else if (!MonitorLayoutApplier.TryApply(previousDisplay, out var displayError))
        {
            success = false;
            AppLogger.Warn($"Failed to revert the temporary display configuration ({displayError}).");
        }

        if (previousAudio is not null && !_audio.TryRestoreDefault(previousAudio))
        {
            success = false;
            AppLogger.Warn("Failed to revert the audio output after cancelling the display profile apply.");
        }

        if (success)
        {
            AppLogger.Info("Temporary display configuration reverted.");
        }

        return success;
    }

    private async void SetConsoleProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_isClosed)
        {
            return;
        }

        if (!TrySaveCurrentProfile(out var savedId) || string.IsNullOrWhiteSpace(savedId))
        {
            return;
        }

        ClearStatus();
        await _saveGate.WaitAsync();

        var previous = _working.ConsoleMode;
        var displayName = _profiles.GetDisplayName(savedId) ?? ProfileNameBox.Text?.Trim() ?? savedId;

        try
        {
            _working.ConsoleMode = savedId;
            _working.DesktopMode = ProfileStore.DesktopProfileId;

            if (await PersistAsync())
            {
                RefreshProfileList(savedId);

                if (!_isClosed)
                {
                    SetStatus(Localizer.Format("ConsoleProfileAssigned", displayName), isError: false);
                }
            }
            else
            {
                _working.ConsoleMode = previous;
            }
        }
        catch (Exception ex)
        {
            _working.ConsoleMode = previous;
            AppLogger.Error("Failed to assign Console profile", ex);

            if (!_isClosed)
            {
                SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private async void ClearConsoleProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_isClosed)
        {
            return;
        }

        ClearStatus();
        await _saveGate.WaitAsync();

        var previous = _working.ConsoleMode;

        try
        {
            _working.ConsoleMode = string.Empty;

            if (await PersistAsync())
            {
                RefreshProfileList();

                if (!_isClosed)
                {
                    SetStatus(Localizer.Get("ConsoleProfileCleared"), isError: false);
                }
            }
            else
            {
                _working.ConsoleMode = previous;
            }
        }
        catch (Exception ex)
        {
            _working.ConsoleMode = previous;
            AppLogger.Error("Failed to clear Console profile", ex);

            if (!_isClosed)
            {
                SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

}
