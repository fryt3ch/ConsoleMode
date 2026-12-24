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
    private void LoadSettings()
    {
        GracePeriodBox.Value = _working.GracePeriodSeconds;
        WinHoldBox.Value = _working.WinHoldSeconds;

        AutoSwitchCheck.IsChecked = _working.AutoSwitch;
        RequireSteamCheck.IsChecked = _working.RequireSteam;
        ApplyDesktopOnStartCheck.IsChecked = _working.ApplyDesktopOnStart;
        DisableBigPictureIntroCheck.IsChecked = _working.DisableBigPictureIntro;
        HideSteamOnDesktopExitCheck.IsChecked = _working.HideSteamOnDesktopExit;

        PlaynitePathBox.Text = _working.PlaynitePath;
        RequirePlayniteCheck.IsChecked = _working.RequirePlaynite;
        PlayniteExitCombo.SelectedIndex = PlayniteExitModes.Normalize(_working.PlayniteExitBehavior) switch
        {
            PlayniteExitModes.Desktop => 1,
            PlayniteExitModes.Leave => 2,
            _ => 0,
        };

        _suppressLauncherChange = true;
        LauncherCombo.SelectedIndex = string.Equals(
            LauncherRegistry.Normalize(_working.Launcher),
            LauncherIds.Playnite,
            StringComparison.Ordinal)
            ? 1
            : 0;
        _suppressLauncherChange = false;

        TVControlCheck.IsChecked = _working.TVControl;
        HAServerBox.Text = _working.HAServer;
        HATokenBox.Text = _working.HAToken;
        TVEntityBox.Text = _working.TVEntity;
        TVSourceBox.Text = _working.TVSource;
        TVHdmiUriBox.Text = _working.TVHdmiUri;
        TVStartupBox.Value = _working.TVStartupSeconds;
        TVAutoHomeCheck.IsChecked = _working.TVAutoHome;
        TVAutoOffCheck.IsChecked = _working.TVAutoOff;

        _suppressLanguageChange = true;
        LanguageCombo.SelectedIndex = _working.Language switch
        {
            "ru" => 1,
            "en" => 2,
            _ => 0,
        };
        _suppressLanguageChange = false;

        UpdateTvEnabled();
        UpdateLauncherUi();
    }

    private void UpdateTvEnabled()
    {
        var enabled = TVControlCheck.IsChecked == true;

        HAServerBox.IsEnabled = enabled;
        HATokenBox.IsEnabled = enabled;
        TVEntityBox.IsEnabled = enabled;
        TVSourceBox.IsEnabled = enabled;
        TVHdmiUriBox.IsEnabled = enabled;
        TVStartupBox.IsEnabled = enabled;
        TVAutoHomeCheck.IsEnabled = enabled;
        TVAutoOffCheck.IsEnabled = enabled;
    }

    private void UpdateLauncherUi()
    {
        var isPlaynite = string.Equals(
            LauncherRegistry.Normalize(_working.Launcher),
            LauncherIds.Playnite,
            StringComparison.Ordinal);

        SteamSettingsPanel.IsVisible = !isPlaynite;
        PlayniteSettingsPanel.IsVisible = isPlaynite;

        GamePickerLabel.Text = Localizer.Get(isPlaynite ? "PlayniteGameLabel" : "SteamGameLabel");
        ToolTip.SetTip(GamePickerLabel, Localizer.Get(isPlaynite ? "PlayniteGameTooltip" : "SteamGameTooltip"));
        ToolTip.SetTip(LauncherGameCombo, Localizer.Get("GamePickerTooltip"));
        LauncherGameCombo.PlaceholderText = Localizer.Get(isPlaynite ? "PlayniteGamePlaceholder" : "SteamGamePlaceholder");

        SchedulePlayniteDetection();
    }

    private void SchedulePlayniteDetection(bool debounce = true)
    {
        if (_isClosed || !_sessionActive)
        {
            return;
        }

        _lastPlayniteDetectionTick = Environment.TickCount64;
        _playniteDetectionCts?.Cancel();
        _playniteDetectionCts?.Dispose();

        var cts = new CancellationTokenSource();
        _playniteDetectionCts = cts;
        var token = cts.Token;
        var manual = PlaynitePathBox.Text?.Trim() ?? string.Empty;

        _ = Task.Run(async () =>
        {
            if (debounce)
            {
                try
                {
                    await Task.Delay(250, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var manualExe = string.IsNullOrWhiteSpace(manual)
                    ? null
                    : PlayniteLocator.GetConfiguredFullscreenExe(manual);
                var autoExe = PlayniteLocator.GetAutoDetectedFullscreenExe();

                bool found;
                string text;
                string tooltip;

                if (!string.IsNullOrWhiteSpace(manual))
                {
                    if (manualExe is not null)
                    {
                        found = true;
                        text = Localizer.Format("PlayniteManualFound", manualExe);
                        tooltip = Localizer.Format("PlayniteManualFoundTooltip", manualExe);
                    }
                    else if (autoExe is not null)
                    {
                        found = false;
                        text = Localizer.Format("PlayniteManualFallback", autoExe);
                        tooltip = Localizer.Format("PlayniteManualFallbackTooltip", autoExe);
                    }
                    else
                    {
                        found = false;
                        text = Localizer.Get("PlayniteManualNotFound");
                        tooltip = Localizer.Get("PlayniteManualNotFoundTooltip");
                    }
                }
                else if (autoExe is not null)
                {
                    found = true;
                    text = Localizer.Format("PlayniteAutoDetected", autoExe);
                    tooltip = Localizer.Format("PlayniteAutoDetectedTooltip", autoExe);
                }
                else
                {
                    found = false;
                    text = Localizer.Get("PlayniteAutoNotFound");
                    tooltip = Localizer.Get("PlayniteAutoNotFoundTooltip");
                }

                if (token.IsCancellationRequested)
                {
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (_isClosed || token.IsCancellationRequested)
                    {
                        return;
                    }

                    PlayniteDetectionBadge.Classes.Set("active", found);
                    PlayniteDetectionBadge.Classes.Set("inactive", !found);
                    PlayniteDetectionText.Text = text;
                    ToolTip.SetTip(PlayniteDetectionBadge, tooltip);
                    ToolTip.SetTip(PlayniteDetectionText, tooltip);
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to update the Playnite detection indicator", ex);
            }
        });
    }

    private void LauncherCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressLauncherChange || _isClosed)
        {
            return;
        }

        var launcher = LauncherCombo.SelectedIndex == 1 ? LauncherIds.Playnite : LauncherIds.Steam;
        if (string.Equals(LauncherRegistry.Normalize(_working.Launcher), launcher, StringComparison.Ordinal))
        {
            return;
        }

        _working.Launcher = launcher;
        UpdateLauncherUi();
        ResetGamesForLauncher();
        QueueAutoSave();
    }

    private void ResetGamesForLauncher()
    {
        _gamesLoaded = false;
        _gamesScanStatus = LauncherScanStatus.Live;
        _gamesUpdatedUtc = null;
        _launcherGames = new List<LauncherGame>();
        _gamesLauncherId = LauncherRegistry.Normalize(_working.Launcher);
        LauncherGameCombo.ItemsSource = _launcherGames;
        LauncherGameCombo.SelectedItem = null;
        _lastGamesRefreshTick = 0;
        UpdateGamesStatus();
        RebuildRulesList();
    }

    private async void BrowsePlayniteButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Localizer.Get("BrowsePlayniteTitle"),
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Playnite") { Patterns = new[] { "Playnite.FullscreenApp.exe", "*.exe" } },
                },
            });

            var file = files.FirstOrDefault();
            if (file is null)
            {
                return;
            }

            PlaynitePathBox.Text = file.Path.LocalPath;
            QueueAutoSave();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to pick the Playnite executable", ex);
        }
    }

    private async void DisableBigPictureIntroCheck_Click(object? sender, RoutedEventArgs e)
    {
        if (_togglingSteamIntro || _suppressAutoSave || _isClosed)
        {
            return;
        }

        var desired = DisableBigPictureIntroCheck.IsChecked == true;
        _togglingSteamIntro = true;
        DisableBigPictureIntroCheck.IsEnabled = false;

        try
        {
            var errorKey = await _host.SetSteamIntroAsync(desired);

            if (!string.IsNullOrWhiteSpace(errorKey))
            {
                DisableBigPictureIntroCheck.IsChecked = !desired;
                SetStatus(Localizer.Get(errorKey), isError: true);
                QueueAutoSave();
                return;
            }

            var status = Localizer.Get(desired ? "SteamIntroEnabled" : "SteamIntroDisabled");

            if (ProcessProbe.IsSteamRunning())
            {
                status += " " + Localizer.Get("SteamIntroRestartRequired");
                SetStatus(status, isError: false, duration: TimeSpan.FromSeconds(10));
            }
            else
            {
                SetStatus(status, isError: false);
            }

            QueueAutoSave();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to change the Steam Big Picture intro state", ex);
            DisableBigPictureIntroCheck.IsChecked = !desired;
            SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            QueueAutoSave();
        }
        finally
        {
            DisableBigPictureIntroCheck.IsEnabled = true;
            _togglingSteamIntro = false;
        }
    }

    private async void LanguageCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressLanguageChange || _isClosed)
        {
            return;
        }

        var language = LanguageCombo.SelectedIndex switch
        {
            1 => "ru",
            2 => "en",
            _ => "system",
        };

        await ApplyLanguageAsync(language);
    }

    private async Task ApplyLanguageAsync(string language)
    {
        var previous = _working.Language;
        _working.Language = language;

        try
        {
            await _host.SetLanguageAsync(language);
            RefreshDynamicTexts();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to change language", ex);
            _working.Language = previous;

            _suppressLanguageChange = true;
            LanguageCombo.SelectedIndex = previous switch
            {
                "ru" => 1,
                "en" => 2,
                _ => 0,
            };
            _suppressLanguageChange = false;

            SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
        }
    }

}
