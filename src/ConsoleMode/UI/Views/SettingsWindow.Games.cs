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
    private void OnLauncherSnapshotChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_isClosed && _sessionActive)
            {
                RebuildRulesList();
            }
        });
    }

    private void UpdateGamesStatus()
    {
        if (_isClosed)
        {
            return;
        }

        var isPlaynite = string.Equals(
            LauncherRegistry.Normalize(_working.Launcher),
            LauncherIds.Playnite,
            StringComparison.Ordinal);

        string text;
        string? tooltip = null;

        if (!_gamesLoaded)
        {
            text = Localizer.Get("GamesSearching");
        }
        else if (isPlaynite && _gamesScanStatus == LauncherScanStatus.Locked)
        {
            text = Localizer.Get("PlayniteGamesLockedStatus");
            tooltip = Localizer.Get("PlayniteGamesLockedTooltip");
        }
        else if (isPlaynite && _gamesScanStatus == LauncherScanStatus.Cached)
        {
            text = _launcherGames.Count == 0
                ? Localizer.Get("GamesNotFound")
                : Localizer.Format("GamesFoundCached", _launcherGames.Count);
            tooltip = Localizer.Format("PlayniteGamesCachedTooltip", FormatCacheTime(_gamesUpdatedUtc));
        }
        else if (isPlaynite && _gamesScanStatus == LauncherScanStatus.Unavailable)
        {
            text = Localizer.Get("GamesNotFound");
            tooltip = Localizer.Get("PlayniteGamesUnavailableTooltip");
        }
        else
        {
            text = _launcherGames.Count == 0
                ? Localizer.Get("GamesNotFound")
                : Localizer.Format("GamesFound", _launcherGames.Count);
        }

        GamesStatusText.Text = text;
        ApplyGamesStatusTooltip(tooltip);
    }

    private void ApplyGamesStatusTooltip(string? statusTooltip)
    {
        if (!string.IsNullOrWhiteSpace(statusTooltip))
        {
            ToolTip.SetTip(GamesStatusText, statusTooltip);
            ToolTip.SetTip(LauncherGameCombo, statusTooltip);
            return;
        }

        ToolTip.SetTip(GamesStatusText, null);
        ToolTip.SetTip(LauncherGameCombo, Localizer.Get("GamePickerTooltip"));
    }

    private static string FormatCacheTime(DateTime? updatedUtc)
    {
        if (!updatedUtc.HasValue)
        {
            return "—";
        }

        return updatedUtc.Value.ToLocalTime().ToString("g", Localizer.Instance.Culture);
    }

    private async Task RefreshGamesAsync()
    {
        if (_refreshingGames || _isClosed)
        {
            return;
        }

        _refreshingGames = true;
        _lastGamesRefreshTick = Environment.TickCount64;

        try
        {
            var launcherId = LauncherRegistry.Normalize(_working.Launcher);
            var provider = _launchers.Get(launcherId);
            var settingsSnapshot = _working.Clone();

            if (!_gamesLoaded)
            {
                UpdateGamesStatus();
            }

            var result = await Task.Run(() => provider.ScanGames(settingsSnapshot));
            if (_isClosed)
            {
                return;
            }

            if (!string.Equals(launcherId, LauncherRegistry.Normalize(_working.Launcher), StringComparison.Ordinal))
            {
                return;
            }

            var games = result.Games;
            var changed = !string.Equals(_gamesLauncherId, launcherId, StringComparison.Ordinal) ||
                !_launcherGames.SequenceEqual(games);

            _gamesLoaded = true;
            _gamesScanStatus = result.Status;
            _gamesUpdatedUtc = result.UpdatedUtc;

            if (!LauncherGameCombo.IsDropDownOpen)
            {
                if (changed)
                {
                    var selected = LauncherGameCombo.SelectedItem as LauncherGame;

                    _launcherGames = games.ToList();
                    _gamesLauncherId = launcherId;
                    LauncherGameCombo.ItemsSource = _launcherGames;

                    if (selected is not null)
                    {
                        LauncherGameCombo.SelectedItem = _launcherGames
                            .FirstOrDefault(game => string.Equals(game.Key, selected.Key, StringComparison.OrdinalIgnoreCase));
                    }

                    RebuildRulesList();
                }

                UpdateGamesStatus();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to load launcher games", ex);
            if (!_isClosed)
            {
                _gamesLoaded = true;
                _gamesScanStatus = LauncherScanStatus.Unavailable;
                _gamesUpdatedUtc = null;
                GamesStatusText.Text = Localizer.Get("GamesError");
                ApplyGamesStatusTooltip(null);
            }
        }
        finally
        {
            _refreshingGames = false;
        }
    }

    private void RebuildRulesList()
    {
        _ = RebuildRulesListAsync();
    }

    private async Task RebuildRulesListAsync()
    {
        if (_isClosed)
        {
            return;
        }

        var version = ++_rulesRebuildVersion;

        if (_refreshingRules)
        {
            _rulesRefreshPending = true;
            return;
        }

        _refreshingRules = true;

        try
        {
            while (!_isClosed && version == _rulesRebuildVersion)
            {
                _rulesRefreshPending = false;
                var rulesSnapshot = new Dictionary<string, string>(_allRules, StringComparer.OrdinalIgnoreCase);
                var settingsSnapshot = _working.Clone();

                RuleBuildResult result;
                try
                {
                    result = await Task.Run(() => BuildRuleItems(rulesSnapshot, settingsSnapshot)).ConfigureAwait(true);
                }
                catch (Exception ex)
                {
                    AppLogger.Error("Failed to build game rules list", ex);
                    return;
                }

                if (_isClosed)
                {
                    return;
                }

                if (version != _rulesRebuildVersion)
                {
                    version = _rulesRebuildVersion;
                    continue;
                }

                if (_rulesRefreshPending)
                {
                    continue;
                }

                var rulesUnchanged =
                    _allRules.Count == rulesSnapshot.Count &&
                    rulesSnapshot.All(pair =>
                        _allRules.TryGetValue(pair.Key, out var current) &&
                        string.Equals(current, pair.Value, StringComparison.Ordinal));

                if (rulesUnchanged)
                {
                    foreach (var pair in result.NormalizedRules)
                    {
                        if (_allRules.ContainsKey(pair.Key))
                        {
                            _allRules[pair.Key] = pair.Value;
                        }
                    }
                }

                RulesList.ItemsSource = result.Items;
                RuleCountText.Text = result.Items.Count == 0
                    ? Localizer.Get("NoRules")
                    : Localizer.Format("RulesCount", result.Items.Count);
                break;
            }
        }
        finally
        {
            _refreshingRules = false;
        }
    }

    private RuleBuildResult BuildRuleItems(
        Dictionary<string, string> rules,
        AppSettings settings)
    {
        var snapshot = _profiles.CaptureSnapshot();
        return RuleListItemBuilder.Build(rules, snapshot, key => ResolveGameDisplay(key, settings));
    }

    private string? ResolveGameDisplay(string key, AppSettings settings)
    {
        foreach (var provider in _launchers.All)
        {
            if (provider.TryGetGameName(key, settings, out var name) && !string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }

        return null;
    }

    private async void AddRule_Click(object? sender, RoutedEventArgs e)
    {
        ClearStatus();

        var profile = GetComboText(RuleProfileCombo, string.Empty);
        if (string.IsNullOrWhiteSpace(profile))
        {
            SetStatus(Localizer.Get("AddRuleNeedProfile"), isError: true);
            return;
        }

        var profileId = _profiles.ResolveId(profile);
        if (profileId is null)
        {
            SetStatus(Localizer.Format("ProfileNotFound", profile), isError: true);
            return;
        }

        var profileName = _profiles.GetDisplayName(profileId) ?? profile;

        string key;
        var manual = ManualProcessBox.Text?.Trim() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(manual))
        {
            if (manual.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                manual = manual[..^4];
            }

            key = manual;
        }
        else if (LauncherGameCombo.SelectedItem is LauncherGame game)
        {
            key = game.Key;
        }
        else
        {
            SetStatus(Localizer.Get("AddRuleNeedGame"), isError: true);
            return;
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            SetStatus(Localizer.Get("AddRuleUnknownGame"), isError: true);
            return;
        }

        var previous = new Dictionary<string, string>(_allRules, StringComparer.OrdinalIgnoreCase);
        _allRules[key] = profileId;
        RebuildRulesList();

        ManualProcessBox.Text = string.Empty;
        LauncherGameCombo.SelectedItem = null;

        if (await SaveGameRulesAsync(previous))
        {
            SetStatus(Localizer.Format("AddRuleAdded", key, profileName), isError: false);
        }
    }

    private async void RemoveRule_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: GameRuleItem item } || _isClosed)
        {
            return;
        }

        ClearStatus();

        var previous = new Dictionary<string, string>(_allRules, StringComparer.OrdinalIgnoreCase);
        _allRules.Remove(item.Key);
        RebuildRulesList();

        await SaveGameRulesAsync(previous);
    }

}
