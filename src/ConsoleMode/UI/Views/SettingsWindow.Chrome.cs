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
    private void OpenDataFolder_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureCreated();
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{AppPaths.Root}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to open data folder", ex);
            SetStatus(Localizer.Get("OpenFolderError"), isError: true);
        }
    }

    private void Tabs_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_initialized)
        {
            return;
        }

        ClearStatus();
        UpdateNavSelection();
        UpdateHeaderSubtitle();

        if (Tabs.SelectedItem == LogTab)
        {
            UpdateLogView(scrollToEnd: true);
        }
        else
        {
            RefreshActiveTab(force: true);
        }
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            UpdateThemeIcon();
            UpdateWindowBackground();
        });
    }

    private void UpdateWindowBackground()
    {
        var level = ActualTransparencyLevel;
        var needsSolidBackground =
            level == WindowTransparencyLevel.None ||
            level == WindowTransparencyLevel.Transparent;

        Background = needsSolidBackground
            ? this.FindResource("AppBackgroundBrush") as IBrush
            : Brushes.Transparent;
    }

    private void ApplyWindowChrome()
    {
        try
        {
            Win32Properties.SetWindowCornerPreference(
                this,
                Win32Properties.WindowCornerPreference.Round);
        }
        catch
        {
            // Older Windows versions do not support rounded corner preferences.
        }

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        try
        {
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var borderColorNone = unchecked((int)DwmColorNone);
            _ = DwmSetWindowAttribute(
                handle,
                DwmBorderColor,
                ref borderColorNone,
                sizeof(int));

            var borderThickness = 0;
            _ = DwmSetWindowAttribute(
                handle,
                DwmVisibleFrameBorderThickness,
                ref borderThickness,
                sizeof(int));
        }
        catch
        {
            // Window frame customization is only available on Windows 11.
        }
    }

    private const uint DwmColorNone = 0xFFFFFFFE;
    private const int DwmBorderColor = 34;
    private const int DwmVisibleFrameBorderThickness = 37;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int value,
        int size);

    private async void ThemeButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_isClosed)
        {
            return;
        }

        var previous = _working.Theme;
        var next = ThemeService.IsDarkEffective() ? "light" : "dark";
        _working.Theme = next;

        try
        {
            await _host.SetThemeAsync(next);
        }
        catch (Exception ex)
        {
            _working.Theme = previous;
            AppLogger.Error("Failed to change theme", ex);
            SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
        }

        UpdateThemeIcon();
    }

    private void UpdateThemeIcon()
    {
        if (ThemeIcon is null || ThemeButton is null)
        {
            return;
        }

        var isDark = ThemeService.IsDarkEffective();
        ThemeIcon.Data = this.FindResource(isDark ? "IconSun" : "IconMoon") as Geometry;
        ToolTip.SetTip(ThemeButton, Localizer.Get(isDark ? "SwitchToLight" : "SwitchToDark"));
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Close();
            return;
        }

        if ((e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            var index = e.Key switch
            {
                Key.D1 or Key.NumPad1 => 0,
                Key.D2 or Key.NumPad2 => 1,
                Key.D3 or Key.NumPad3 => 2,
                Key.D4 or Key.NumPad4 => 3,
                Key.D5 or Key.NumPad5 => 4,
                _ => -1,
            };

            if (index >= 0)
            {
                Tabs.SelectedIndex = index;
                e.Handled = true;
            }
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == WindowStateProperty)
        {
            UpdateMaximizeIcon();
        }
    }

    private void UpdateMaximizeIcon()
    {
        if (MaximizeIcon is null || MaximizeButton is null)
        {
            return;
        }

        var maximized = WindowState == WindowState.Maximized;
        MaximizeIcon.Text = maximized ? "\uE923" : "\uE922";
        ToolTip.SetTip(MaximizeButton, Localizer.Get(maximized ? "Restore" : "Maximize"));
    }

    private void MinimizeButton_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Nav_Click(object? sender, RoutedEventArgs e)
    {
        var index = SectionIndex((sender as Control)?.Tag as string);
        if (index >= 0)
        {
            Tabs.SelectedIndex = index;
        }
    }

    private void UpdateNavSelection()
    {
        var buttons = GetNavButtons();
        for (var i = 0; i < buttons.Length; i++)
        {
            buttons[i].Classes.Set("selected", i == Tabs.SelectedIndex);
        }
    }

    private void UpdateHeaderSubtitle()
    {
        if (HeaderSubtitle is not null)
        {
            HeaderSubtitle.Text = Localizer.Get(SectionKey(Tabs.SelectedIndex));
        }
    }

    private Button[] GetNavButtons() =>
    [
        NavGeneralButton,
        NavProfilesButton,
        NavTvButton,
        NavGamesButton,
        NavLogButton,
    ];

    private static string SectionKey(int index) => index switch
    {
        0 => "TabGeneral",
        1 => "TabProfiles",
        2 => "TabTv",
        3 => "TabGames",
        4 => "TabLog",
        _ => "Settings",
    };

    private static int SectionIndex(string? key) => key switch
    {
        "TabGeneral" => 0,
        "TabProfiles" => 1,
        "TabTv" => 2,
        "TabGames" => 3,
        "TabLog" => 4,
        _ => -1,
    };

    private void RefreshDynamicTexts()
    {
        ClearStatus();

        _profiles.InvalidateSummaryCache();
        RefreshProfiles();
        RefreshProfileList();

        UpdateThemeIcon();
        UpdateNavSelection();
        UpdateHeaderSubtitle();
        UpdateMaximizeIcon();
        UpdateMonitoringStatus();
        UpdateModeStatus();
        UpdateGamepadStatus();
        UpdateLauncherUi();
        UpdateGamesStatus();
        RebuildRulesList();

        if (Tabs.SelectedItem == LogTab)
        {
            UpdateLogView(scrollToEnd: true);
        }
    }

}
