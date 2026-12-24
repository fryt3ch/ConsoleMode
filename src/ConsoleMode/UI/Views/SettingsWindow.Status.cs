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
    private void OnEngineStatusChanged(EngineState state)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_isClosed && _sessionActive)
            {
                UpdateMonitoringStatus();
                UpdateModeStatus();
            }
        });
    }

    private void UpdateMonitoringStatus()
    {
        if (MonitoringStatusText is null || MonitoringStatusBadge is null)
        {
            return;
        }

        var active = _host.CurrentState.MonitoringEnabled;
        MonitoringStatusText.Text = Localizer.Get(active ? "ActiveStatus" : "InactiveStatus");
        MonitoringStatusBadge.Classes.Set("active", active);
        MonitoringStatusBadge.Classes.Set("inactive", !active);
    }

    private void UpdateModeStatus()
    {
        if (ModeStatusText is null || ModeStatusBadge is null)
        {
            return;
        }

        var isConsole = _host.CurrentState.IsConsole;
        ModeStatusText.Text = Localizer.Get(isConsole ? "ModeConsoleShort" : "ModeDesktopShort");
        ModeStatusBadge.Classes.Set("console", isConsole);
        ModeStatusBadge.Classes.Set("desktop", !isConsole);
    }

    private void UpdateGamepadStatus()
    {
        if (GamepadCountText is null || GamepadStatusBadge is null)
        {
            return;
        }

        var count = XInput.GetConnectedControllerCount();
        GamepadCountText.Text = count.ToString();
        GamepadStatusBadge.Classes.Set("empty", count == 0);
        ToolTip.SetTip(GamepadStatusBadge, Localizer.Format("GamepadsConnected", count));
    }

    private async void MonitoringStatusBadge_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_isClosed || _togglingMonitoring)
        {
            return;
        }

        var point = e.GetCurrentPoint(MonitoringStatusBadge);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Handled = true;
        _togglingMonitoring = true;

        try
        {
            await _host.ToggleMonitoringAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to toggle monitoring", ex);
            if (!_isClosed)
            {
                SetStatus(Localizer.Format("SaveError", ex.Message), isError: true);
            }
        }
        finally
        {
            _togglingMonitoring = false;
        }
    }

    private void SetStatus(string text, bool isError, TimeSpan? duration = null)
    {
        _statusTimer?.Stop();
        _statusFadeTimer?.Stop();

        var hasText = !string.IsNullOrWhiteSpace(text);

        StatusText.Text = text;
        StatusPanel.Classes.Set("success", hasText && !isError);
        StatusPanel.Classes.Set("error", hasText && isError);

        if (!hasText)
        {
            StatusPanel.IsVisible = false;
            return;
        }

        StatusPanel.Opacity = 1;
        StatusPanel.IsVisible = true;

        _statusTimer ??= new DispatcherTimer();
        _statusTimer.Interval = duration ?? TimeSpan.FromSeconds(isError ? 5 : 3);
        _statusTimer.Tick -= OnStatusTimerTick;
        _statusTimer.Tick += OnStatusTimerTick;
        _statusTimer.Start();
    }

    private void OnStatusTimerTick(object? sender, EventArgs e)
    {
        _statusTimer?.Stop();

        if (_isClosed)
        {
            return;
        }

        StatusPanel.Opacity = 0;

        _statusFadeTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _statusFadeTimer.Tick -= OnStatusFadeTimerTick;
        _statusFadeTimer.Tick += OnStatusFadeTimerTick;
        _statusFadeTimer.Start();
    }

    private void OnStatusFadeTimerTick(object? sender, EventArgs e)
    {
        _statusFadeTimer?.Stop();

        if (!_isClosed)
        {
            StatusPanel.IsVisible = false;
            StatusText.Text = string.Empty;
        }
    }

    private void ClearStatus()
    {
        _statusTimer?.Stop();
        _statusFadeTimer?.Stop();
        StatusText.Text = string.Empty;
        StatusPanel.IsVisible = false;
    }

}
