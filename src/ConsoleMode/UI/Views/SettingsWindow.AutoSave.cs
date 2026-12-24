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
    private void QueueAutoSave()
    {
        if (!_initialized || _suppressAutoSave || _isClosed)
        {
            return;
        }

        _autoSavePending = true;
        _autoSaveCts?.Cancel();
        _autoSaveCts?.Dispose();

        var cts = new CancellationTokenSource();
        _autoSaveCts = cts;
        var token = cts.Token;

        _ = AutoSaveDelayedAsync(token);
    }

    private async Task AutoSaveDelayedAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(400, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_isClosed || token.IsCancellationRequested)
        {
            return;
        }

        _autoSavePending = false;
        await AutoSaveAsync().ConfigureAwait(true);
    }

    private void CancelPendingAutoSave()
    {
        _autoSavePending = false;
        _autoSaveCts?.Cancel();
        _autoSaveCts?.Dispose();
        _autoSaveCts = null;
    }

    public async Task FlushPendingAutoSaveAsync()
    {
        var shouldSave = _autoSavePending;
        CancelPendingAutoSave();

        if (shouldSave && !_isClosed)
        {
            await AutoSaveAsync().ConfigureAwait(true);
            return;
        }

        await _saveGate.WaitAsync().ConfigureAwait(true);
        _saveGate.Release();
    }

    private async Task AutoSaveAsync()
    {
        await _saveGate.WaitAsync();

        try
        {
            if (_isClosed)
            {
                return;
            }

            if (await PersistAsync() && !_isClosed && _sessionActive)
            {
                ClearStatus();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to apply settings", ex);

            if (!_isClosed && _sessionActive)
            {
                SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private async Task<bool> PersistAsync()
    {
        CancelPendingAutoSave();

        if (!TryBuildSettings(out var settings, out var error))
        {
            if (!_isClosed)
            {
                SetStatus(error, isError: true);
            }

            return false;
        }

        await _host.ApplySettingsAsync(settings, AutostartCheck.IsChecked == true);
        _working = settings;
        return true;
    }

    private bool TryBuildSettings(out AppSettings settings, out string error)
    {
        settings = _working.Clone();
        settings.GameProfiles = new Dictionary<string, string>(_allRules, StringComparer.OrdinalIgnoreCase);
        settings.Language = _working.Language;

        var consoleReference = _working.ConsoleMode?.Trim() ?? string.Empty;
        settings.ConsoleMode = _profileSnapshot?.ResolveId(consoleReference) ?? consoleReference;
        settings.DesktopMode = ProfileStore.DesktopProfileId;

        settings.Launcher = LauncherCombo.SelectedIndex == 1 ? LauncherIds.Playnite : LauncherIds.Steam;

        settings.GracePeriodSeconds = ToInt(GracePeriodBox.Value, _working.GracePeriodSeconds);
        settings.WinHoldSeconds = ToInt(WinHoldBox.Value, _working.WinHoldSeconds);
        settings.AutoSwitch = AutoSwitchCheck.IsChecked == true;
        settings.RequireSteam = RequireSteamCheck.IsChecked == true;
        settings.ApplyDesktopOnStart = ApplyDesktopOnStartCheck.IsChecked == true;
        settings.DisableBigPictureIntro = DisableBigPictureIntroCheck.IsChecked == true;
        settings.HideSteamOnDesktopExit = HideSteamOnDesktopExitCheck.IsChecked == true;

        settings.PlaynitePath = PlaynitePathBox.Text?.Trim() ?? string.Empty;
        settings.RequirePlaynite = RequirePlayniteCheck.IsChecked == true;
        settings.PlayniteExitBehavior = PlayniteExitCombo.SelectedIndex switch
        {
            1 => PlayniteExitModes.Desktop,
            2 => PlayniteExitModes.Leave,
            _ => PlayniteExitModes.Close,
        };

        settings.TVControl = TVControlCheck.IsChecked == true;
        settings.HAServer = HAServerBox.Text?.Trim() ?? string.Empty;
        settings.HAToken = HATokenBox.Text ?? string.Empty;
        settings.TVEntity = TVEntityBox.Text?.Trim() ?? string.Empty;
        settings.TVSource = TVSourceBox.Text?.Trim() ?? string.Empty;
        settings.TVHdmiUri = TVHdmiUriBox.Text?.Trim() ?? string.Empty;
        settings.TVStartupSeconds = ToInt(TVStartupBox.Value, _working.TVStartupSeconds);
        settings.TVAutoHome = TVAutoHomeCheck.IsChecked == true;
        settings.TVAutoOff = TVAutoOffCheck.IsChecked == true;

        return SettingsValidator.TryValidate(settings, out error);
    }

    private async Task<bool> SaveGameRulesAsync(Dictionary<string, string> previousRules)
    {
        await _saveGate.WaitAsync();

        try
        {
            if (_isClosed)
            {
                return false;
            }

            var rules = new Dictionary<string, string>(_allRules, StringComparer.OrdinalIgnoreCase);
            await _host.SaveGameRulesAsync(rules);
            _working.GameProfiles = new Dictionary<string, string>(rules, StringComparer.OrdinalIgnoreCase);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to save game profile rules", ex);

            _allRules.Clear();
            foreach (var pair in previousRules)
            {
                _allRules[pair.Key] = pair.Value;
            }

            RebuildRulesList();

            if (!_isClosed)
            {
                SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            }

            return false;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private static string GetComboText(ComboBox combo, string fallback)
    {
        if (combo.SelectedItem is string selected && !string.IsNullOrWhiteSpace(selected))
        {
            return selected.Trim();
        }

        if (!string.IsNullOrWhiteSpace(combo.Text))
        {
            return combo.Text!.Trim();
        }

        return fallback;
    }

    private static int ToInt(decimal? value, int fallback)
    {
        if (!value.HasValue)
        {
            return fallback;
        }

        return (int)Math.Round(value.Value, MidpointRounding.AwayFromZero);
    }
}
