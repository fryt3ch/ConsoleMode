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
    private static void UpdateProfileCombo(
        ComboBox combo,
        ProfileSnapshot snapshot,
        string? fallbackReference = null)
    {
        var profiles = snapshot.Names;

        if (combo.IsDropDownOpen)
        {
            return;
        }

        var current = (combo.ItemsSource as IEnumerable<string>)?.ToList() ?? new List<string>();
        if (current.SequenceEqual(profiles, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var currentText = combo.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(currentText))
        {
            currentText = combo.Text;
        }

        var currentId = string.IsNullOrWhiteSpace(currentText)
            ? null
            : snapshot.ResolveId(currentText);
        var reference = fallbackReference ?? currentId;

        combo.ItemsSource = new List<string>(profiles);

        if (!string.IsNullOrWhiteSpace(currentText) &&
            profiles.Contains(currentText, StringComparer.OrdinalIgnoreCase))
        {
            combo.SelectedItem = profiles.First(profile =>
                string.Equals(profile, currentText, StringComparison.OrdinalIgnoreCase));
            return;
        }

        if (!string.IsNullOrWhiteSpace(reference))
        {
            var fallbackName = snapshot.GetDisplayName(reference);
            if (!string.IsNullOrWhiteSpace(fallbackName) &&
                profiles.Contains(fallbackName, StringComparer.OrdinalIgnoreCase))
            {
                combo.SelectedItem = profiles.First(profile =>
                    string.Equals(profile, fallbackName, StringComparison.OrdinalIgnoreCase));
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(currentText))
        {
            combo.Text = currentText;
        }
    }

    private void RefreshProfileList(string? selectAfterId = null)
    {
        _ = RefreshProfileListAsync(selectAfterId);
    }

    private async Task RefreshProfileListAsync(string? selectAfterId = null)
    {
        if (_isClosed)
        {
            return;
        }

        if (selectAfterId is not null)
        {
            _pendingProfileSelectionId = selectAfterId;
        }

        if (_refreshingProfileList)
        {
            _profileListRefreshPending = true;
            return;
        }

        _refreshingProfileList = true;
        _lastProfileListRefreshTick = Environment.TickCount64;

        try
        {
            do
            {
                _profileListRefreshPending = false;
                var pendingSelectionId = _pendingProfileSelectionId;
                _pendingProfileSelectionId = null;
                var rulesSnapshot = new Dictionary<string, string>(_allRules, StringComparer.OrdinalIgnoreCase);

                var (snapshot, items, usedByGames) = await Task.Run(() =>
                {
                    var profileSnapshot = _profiles.CaptureSnapshot();
                    var profileItems = profileSnapshot.GetItems().ToList();
                    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var profile in rulesSnapshot.Values)
                    {
                        if (string.IsNullOrWhiteSpace(profile))
                        {
                            continue;
                        }

                        used.Add(profileSnapshot.ResolveId(profile) ?? profile.Trim());
                    }

                    return (profileSnapshot, profileItems, used);
                }).ConfigureAwait(true);

                if (_isClosed)
                {
                    return;
                }

                _profileSnapshot = snapshot;
                var consoleId = snapshot.ResolveId(_working.ConsoleMode) ??
                                (string.IsNullOrWhiteSpace(_working.ConsoleMode) ? null : _working.ConsoleMode.Trim());

                foreach (var item in items)
                {
                    item.IsConsole = string.Equals(item.Id, consoleId, StringComparison.OrdinalIgnoreCase);
                    item.IsUsed = usedByGames.Contains(item.Id);
                }

                if (SameProfileItems(_profileItems, items) && pendingSelectionId is null)
                {
                    continue;
                }

                var selectedId = pendingSelectionId ?? (ProfilesList.SelectedItem as ProfileListItem)?.Id;

                _suppressProfileSelection = true;
                ProfilesList.ItemsSource = items;
                _profileItems = items.ToList();
                ProfilesEmptyText.IsVisible = _profileItems.Count == 0;

                if (!string.IsNullOrWhiteSpace(selectedId))
                {
                    ProfilesList.SelectedItem = items.FirstOrDefault(item =>
                        string.Equals(item.Id, selectedId, StringComparison.OrdinalIgnoreCase));
                }

                _suppressProfileSelection = false;
                UpdateProfileActions();
            } while (_profileListRefreshPending && !_isClosed);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to refresh the display profile list", ex);
        }
        finally
        {
            _refreshingProfileList = false;
        }
    }

    private static bool SameProfileItems(
        IReadOnlyList<ProfileListItem> left,
        IReadOnlyList<ProfileListItem> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Id, right[i].Id, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left[i].Name, right[i].Name, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left[i].Summary, right[i].Summary, StringComparison.Ordinal) ||
                left[i].IsUsed != right[i].IsUsed ||
                left[i].IsConsole != right[i].IsConsole)
            {
                return false;
            }
        }

        return true;
    }

    private void UpdateComboProfileTooltip(
        ComboBox combo,
        string fallback,
        ProfileSnapshot snapshot)
    {
        var profile = GetComboText(combo, fallback);
        var summary = string.IsNullOrWhiteSpace(profile)
            ? string.Empty
            : snapshot.GetSummary(profile);

        ToolTip.SetTip(combo, string.IsNullOrWhiteSpace(summary) ? null : summary);
    }

    private void ProfilesList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressProfileSelection)
        {
            return;
        }

        if (ProfilesList.SelectedItem is ProfileListItem item)
        {
            LoadProfileIntoEditor(item.Id, asCopy: false);
        }

        UpdateProfileActions();
    }

    private void UpdateProfileActions()
    {
        if (ApplyProfileButton is null ||
            SetConsoleProfileButton is null ||
            ClearConsoleProfileButton is null ||
            DuplicateProfileButton is null ||
            DeleteProfileButton is null)
        {
            return;
        }

        var selected = ProfilesList.SelectedItem as ProfileListItem;
        var hasSelection = selected is not null;
        var isConsole = selected?.IsConsole == true;

        DuplicateProfileButton.IsVisible = hasSelection;
        SetConsoleProfileButton.IsVisible = hasSelection && !isConsole;
        ClearConsoleProfileButton.IsVisible = hasSelection && isConsole;
        DeleteProfileButton.IsVisible = hasSelection;
    }

    private void SelectProfileById(string id)
    {
        var item = _profileItems.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));

        if (item is null)
        {
            return;
        }

        _suppressProfileSelection = true;
        ProfilesList.SelectedItem = item;
        _suppressProfileSelection = false;
        UpdateProfileActions();
    }

    private void NewProfile_Click(object? sender, RoutedEventArgs e)
    {
        ClearEditor();
        ProfileNameBox.Focus();
    }

    private void DuplicateProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not ProfileListItem selected)
        {
            SetStatus(Localizer.Get("SelectProfile"), isError: true);
            return;
        }

        LoadProfileIntoEditor(selected.Id, asCopy: true);
        ProfileNameBox.Focus();
    }

    private void SaveProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (TrySaveCurrentProfile(out _))
        {
            SetStatus(Localizer.Get("ProfileSaved"), isError: false);
        }
    }

    private void DeleteProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not ProfileListItem selected)
        {
            SetStatus(Localizer.Get("SelectProfile"), isError: true);
            return;
        }

        if (IsProfileInUse(selected.Id))
        {
            SetStatus(Localizer.Get("ProfileInUse"), isError: true);
            return;
        }

        if (_profiles.TryDelete(selected.Id, out var errorKey))
        {
            SetStatus(Localizer.Get("ProfileDeleted"), isError: false);

            if (string.Equals(_editingId, selected.Id, StringComparison.OrdinalIgnoreCase))
            {
                ClearEditor();
            }

            RefreshProfileList();
            RefreshProfiles();
            RebuildRulesList();
            return;
        }

        SetStatus(Localizer.Get(errorKey ?? "ProfileDeleteFailed"), isError: true);
    }

    private HashSet<string> GetUsedProfiles()
    {
        var used = GetGameUsedProfiles();
        AddProfileReference(used, _working.ConsoleMode);
        AddProfileReference(used, _working.DesktopMode);
        AddProfileReference(used, ProfileStore.DesktopProfileId);
        return used;
    }

    private HashSet<string> GetGameUsedProfiles()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var profile in _allRules.Values)
        {
            AddProfileReference(used, profile);
        }

        return used;
    }

    private void AddProfileReference(HashSet<string> used, string? profile)
    {
        if (string.IsNullOrWhiteSpace(profile))
        {
            return;
        }

        used.Add(_profiles.ResolveId(profile) ?? profile.Trim());
    }

    private bool IsProfileInUse(string id)
    {
        var normalized = _profiles.ResolveId(id) ?? id;
        return GetUsedProfiles().Contains(normalized);
    }

}
