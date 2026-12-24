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

namespace ConsoleMode.Views;

public sealed partial class SettingsWindow : Window
{
    private const int MaxLogLines = 2000;

    private readonly Func<AppSettings, bool, Task> _onSave;
    private readonly Func<string, Task> _onLanguageChanged;
    private readonly Func<string, Task> _onThemeChanged;
    private readonly Func<Task> _onToggleMonitoring;
    private readonly Func<Dictionary<string, string>, Task> _onGameRulesChanged;
    private readonly Func<bool, Task<string?>> _onSteamIntroChanged;
    private readonly IEngineStatusProvider _engineStatus;
    private readonly ProfileStore _profiles;
    private readonly AudioSessionService _audio;
    private readonly LauncherRegistry _launchers;
    private readonly Dictionary<string, string> _allRules;
    private readonly ConcurrentQueue<string> _logQueue = new();
    private readonly List<string> _logLines = new();
    private readonly SemaphoreSlim _saveGate = new(1, 1);

    private static readonly TimeSpan ProfilesRefreshInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ProfileListRefreshInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan GamesRefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AudioRefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MonitorsRefreshInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PlayniteDetectionInterval = TimeSpan.FromSeconds(10);

    private AppSettings _working;
    private ProfileSnapshot? _profileSnapshot;
    private CancellationTokenSource? _autoSaveCts;
    private bool _autoSavePending;
    private long _lastProfilesRefreshTick;
    private long _lastProfileListRefreshTick;
    private long _lastGamesRefreshTick;
    private long _lastAudioRefreshTick;
    private long _lastMonitorsRefreshTick;
    private long _lastPlayniteDetectionTick;
    private List<LauncherGame> _launcherGames = new();
    private string _gamesLauncherId = LauncherIds.Steam;
    private LauncherScanStatus _gamesScanStatus = LauncherScanStatus.Live;
    private DateTime? _gamesUpdatedUtc;
    private DispatcherTimer? _refreshTimer;
    private DispatcherTimer? _statusTimer;
    private DispatcherTimer? _statusFadeTimer;
    private DispatcherTimer? _logFlushTimer;
    private bool _isClosed;
    private bool _allowClose;
    private bool _closedCleanupDone;
    private bool _sessionActive;
    private CancellationTokenSource? _sessionCts;
    private bool _initialized;
    private bool _suppressLanguageChange = true;
    private bool _suppressLauncherChange = true;
    private bool _suppressAutoSave;
    private bool _refreshingGames;
    private bool _refreshingProfiles;
    private bool _refreshingRules;
    private bool _rulesRefreshPending;
    private int _rulesRebuildVersion;
    private CancellationTokenSource? _playniteDetectionCts;
    private bool _gamesLoaded;
    private bool _logSubscribed;
    private bool _refreshingProfileList;
    private bool _profileListRefreshPending;
    private string? _pendingProfileSelectionId;
    private bool _suppressProfileSelection;
    private bool _togglingMonitoring;
    private bool _togglingSteamIntro;
    private bool _applyingDisplayDraft;
    private List<ProfileListItem> _profileItems = new();

    private string? _editingId;
    private bool _editorDirty;
    private bool _suppressEditorEvents;
    private bool _refreshingMonitors;
    private bool _layoutInitialized;
    private List<MonitorOption> _monitors = new();

    private const string NoAudioDeviceId = "";
    private bool _refreshingAudio;
    private bool _suppressAudioEvents;
    private List<AudioDeviceInfo> _audioDevices = new();
    private List<AudioDeviceOption> _audioOptions = new();
    private List<AudioDeviceChoice> _audioChoices = new();

    public SettingsWindow(
        AppSettings settings,
        Func<AppSettings, bool, Task> onSave,
        Func<string, Task> onLanguageChanged,
        Func<string, Task> onThemeChanged,
        Func<Task> onToggleMonitoring,
        Func<Dictionary<string, string>, Task> onGameRulesChanged,
        Func<bool, Task<string?>> onSteamIntroChanged,
        IEngineStatusProvider engineStatus,
        ProfileStore profiles,
        AudioSessionService audio,
        LauncherRegistry launchers)
    {
        _working = settings;
        _profiles = profiles;
        _audio = audio;
        _launchers = launchers;
        _allRules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (settings.GameProfiles is not null)
        {
            foreach (var pair in settings.GameProfiles)
            {
                _allRules[pair.Key] = pair.Value;
            }
        }
        _onSave = onSave;
        _onLanguageChanged = onLanguageChanged;
        _onThemeChanged = onThemeChanged;
        _onToggleMonitoring = onToggleMonitoring;
        _onGameRulesChanged = onGameRulesChanged;
        _onSteamIntroChanged = onSteamIntroChanged;
        _engineStatus = engineStatus;

        InitializeComponent();

        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://ConsoleMode/Assets/app.ico")));
        TransparencyLevelHint = new[]
        {
            WindowTransparencyLevel.Mica,
            WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Blur,
        };

        Closing += OnClosing;
        Closed += OnClosed;

        TVControlCheck.Click += (_, _) =>
        {
            UpdateTvEnabled();
            QueueAutoSave();
        };

        AutoSwitchCheck.Click += (_, _) => QueueAutoSave();
        RequireSteamCheck.Click += (_, _) => QueueAutoSave();
        ApplyDesktopOnStartCheck.Click += (_, _) => QueueAutoSave();
        AutostartCheck.Click += (_, _) => QueueAutoSave();
        HideSteamOnDesktopExitCheck.Click += (_, _) => QueueAutoSave();
        DisableBigPictureIntroCheck.Click += DisableBigPictureIntroCheck_Click;
        RequirePlayniteCheck.Click += (_, _) => QueueAutoSave();
        PlayniteExitCombo.SelectionChanged += (_, _) => QueueAutoSave();
        PlaynitePathBox.LostFocus += (_, _) => QueueAutoSave();
        PlaynitePathBox.TextChanged += (_, _) => SchedulePlayniteDetection();
        BrowsePlayniteButton.Click += BrowsePlayniteButton_Click;
        TVAutoHomeCheck.Click += (_, _) => QueueAutoSave();
        TVAutoOffCheck.Click += (_, _) => QueueAutoSave();

        ProfileNameBox.TextChanged += (_, _) => MarkEditorDirty();
        LayoutEditor.Changed += (_, _) => MarkEditorDirty();

        GracePeriodBox.ValueChanged += (_, _) => QueueAutoSave();
        WinHoldBox.ValueChanged += (_, _) => QueueAutoSave();
        TVStartupBox.ValueChanged += (_, _) => QueueAutoSave();

        HAServerBox.LostFocus += (_, _) => QueueAutoSave();
        HATokenBox.LostFocus += (_, _) => QueueAutoSave();
        TVEntityBox.LostFocus += (_, _) => QueueAutoSave();
        TVSourceBox.LostFocus += (_, _) => QueueAutoSave();
        TVHdmiUriBox.LostFocus += (_, _) => QueueAutoSave();

        PropertyChanged += OnWindowPropertyChanged;

        if (Application.Current is not null)
        {
            Application.Current.ActualThemeVariantChanged += OnActualThemeVariantChanged;
        }

        LoadSettings();
        _suppressLanguageChange = false;
        _initialized = true;
        UpdateThemeIcon();
        UpdateNavSelection();
        UpdateHeaderSubtitle();
        UpdateMaximizeIcon();

        _engineStatus.StateChanged += OnEngineStatusChanged;
        UpdateMonitoringStatus();
        UpdateModeStatus();
        UpdateGamepadStatus();
    }

    public void ShowFromHost()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        if (!IsVisible)
        {
            Show();
        }

        StartSession();
    }

    public void CloseForShutdown()
    {
        _allowClose = true;
        EndSession();

        if (IsVisible)
        {
            Close();
        }
        else
        {
            _isClosed = true;
            CleanupClosed();
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose || _closedCleanupDone)
        {
            return;
        }

        e.Cancel = true;
        _ = FlushPendingAutoSaveAsync();
        EndSession();
        Hide();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        CleanupClosed();
    }

    private void CleanupClosed()
    {
        if (_closedCleanupDone)
        {
            return;
        }

        _closedCleanupDone = true;
        EndSession();

        PropertyChanged -= OnWindowPropertyChanged;
        _engineStatus.StateChanged -= OnEngineStatusChanged;

        if (Application.Current is not null)
        {
            Application.Current.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        }
    }

    private void StartSession()
    {
        if (_isClosed || _sessionActive)
        {
            return;
        }

        _sessionActive = true;
        _sessionCts?.Dispose();
        _sessionCts = new CancellationTokenSource();

        _refreshTimer?.Stop();
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _refreshTimer.Tick += (_, _) => RefreshTimer_Tick();
        _refreshTimer.Start();

        _launchers.SnapshotChanged += OnLauncherSnapshotChanged;

        UpdateWindowBackground();
        ApplyWindowChrome();
        UpdateNavSelection();
        UpdateHeaderSubtitle();
        UpdateThemeIcon();
        UpdateMaximizeIcon();
        UpdateMonitoringStatus();
        UpdateModeStatus();
        UpdateGamepadStatus();
        SchedulePlayniteDetection();

        var token = _sessionCts.Token;
        Dispatcher.UIThread.Post(
            () => _ = InitializeDeferredAsync(token),
            DispatcherPriority.Background);
    }

    private void EndSession()
    {
        _sessionActive = false;

        _sessionCts?.Cancel();
        _sessionCts?.Dispose();
        _sessionCts = null;

        _playniteDetectionCts?.Cancel();
        _playniteDetectionCts?.Dispose();
        _playniteDetectionCts = null;

        _refreshTimer?.Stop();
        _refreshTimer = null;

        _launchers.SnapshotChanged -= OnLauncherSnapshotChanged;

        _logFlushTimer?.Stop();
        _logFlushTimer = null;

        _statusTimer?.Stop();
        _statusTimer = null;

        _statusFadeTimer?.Stop();
        _statusFadeTimer = null;

        if (_logSubscribed)
        {
            AppLogger.LineWritten -= OnLogLine;
            _logSubscribed = false;
        }

        while (_logQueue.TryDequeue(out _))
        {
        }

        ClearStatus();
    }

    private async Task InitializeDeferredAsync(CancellationToken token)
    {
        if (_isClosed || token.IsCancellationRequested)
        {
            return;
        }

        try
        {
            SubscribeLog();
            _logFlushTimer?.Stop();
            _logFlushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _logFlushTimer.Tick += (_, _) => FlushLogBuffer();
            _logFlushTimer.Start();

            try
            {
                var autostart = await Task.Run(AutostartService.IsEnabled, token).ConfigureAwait(true);
                if (_isClosed || token.IsCancellationRequested)
                {
                    return;
                }

                AutostartCheck.IsChecked = autostart;
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (_isClosed || token.IsCancellationRequested)
            {
                return;
            }

            _ = RefreshProfilesAsync();
            _ = RebuildRulesListAsync();
            RefreshActiveTab(force: false);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to initialize settings window", ex);
        }
    }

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

    private void SubscribeLog()
    {
        if (_logSubscribed)
        {
            return;
        }

        AppLogger.LineWritten += OnLogLine;
        _logSubscribed = true;

        while (_logQueue.TryDequeue(out _))
        {
        }

        _logLines.Clear();
        _logLines.AddRange(AppLogger.GetRecentLines(500));
        UpdateLogView(scrollToEnd: true);
    }

    private void OnLogLine(string line)
    {
        _logQueue.Enqueue(line);
    }

    private void FlushLogBuffer()
    {
        if (_isClosed || !_sessionActive)
        {
            return;
        }

        var added = false;
        while (_logQueue.TryDequeue(out var line))
        {
            _logLines.Add(line);
            added = true;
        }

        if (!added)
        {
            return;
        }

        if (_logLines.Count > MaxLogLines)
        {
            _logLines.RemoveRange(0, _logLines.Count - MaxLogLines);
        }

        if (Tabs.SelectedItem == LogTab)
        {
            UpdateLogView(scrollToEnd: true);
        }
    }

    private void UpdateLogView(bool scrollToEnd)
    {
        if (_isClosed)
        {
            return;
        }

        LogTextBox.Text = _logLines.Count == 0
            ? Localizer.Get("NoLogEntries")
            : string.Join(Environment.NewLine, _logLines);

        if (scrollToEnd)
        {
            LogTextBox.CaretIndex = LogTextBox.Text?.Length ?? 0;
            LogTextBox.SelectionStart = LogTextBox.CaretIndex;
            LogTextBox.SelectionEnd = LogTextBox.CaretIndex;
        }
    }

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

    private static bool IsDue(long lastTick, TimeSpan interval) =>
        lastTick == 0 || Environment.TickCount64 - lastTick >= (long)interval.TotalMilliseconds;

    private void RefreshActiveTab(bool force)
    {
        if (_isClosed || !_sessionActive)
        {
            return;
        }

        if (Tabs.SelectedItem == GeneralTab)
        {
            if (force || IsDue(_lastProfilesRefreshTick, ProfilesRefreshInterval))
            {
                _ = RefreshProfilesAsync();
            }

            if (force || IsDue(_lastPlayniteDetectionTick, PlayniteDetectionInterval))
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

    private void RefreshTimer_Tick()
    {
        if (_isClosed || !_sessionActive)
        {
            return;
        }

        UpdateGamepadStatus();

        if (Tabs.SelectedItem == GeneralTab)
        {
            if (IsDue(_lastProfilesRefreshTick, ProfilesRefreshInterval))
            {
                _ = RefreshProfilesAsync();
            }

            if (string.Equals(LauncherRegistry.Normalize(_working.Launcher), LauncherIds.Playnite, StringComparison.Ordinal) &&
                IsDue(_lastPlayniteDetectionTick, PlayniteDetectionInterval))
            {
                SchedulePlayniteDetection(debounce: false);
            }
        }
        else if (Tabs.SelectedItem == GamesTab)
        {
            if (IsDue(_lastProfilesRefreshTick, ProfilesRefreshInterval))
            {
                _ = RefreshProfilesAsync();
            }

            if (IsDue(_lastGamesRefreshTick, GamesRefreshInterval))
            {
                _ = RefreshGamesAsync();
            }
        }
        else if (Tabs.SelectedItem == ProfilesTab)
        {
            if (IsDue(_lastProfileListRefreshTick, ProfileListRefreshInterval))
            {
                _ = RefreshProfileListAsync();
            }

            if (IsDue(_lastAudioRefreshTick, AudioRefreshInterval))
            {
                _ = RefreshAudioDevicesAsync();
            }

            if (IsDue(_lastMonitorsRefreshTick, MonitorsRefreshInterval))
            {
                _ = RefreshMonitorsAsync();
            }
        }
    }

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
        var knownIds = new HashSet<string>(
            devices.Select(device => device.Id),
            StringComparer.OrdinalIgnoreCase);

        var blockedIds = new HashSet<string>(
            blacklist?.Select(device => device.Id) ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);

        var options = new List<AudioDeviceOption>
        {
            new()
            {
                Id = NoAudioDeviceId,
                Name = string.Empty,
                DisplayName = Localizer.Get("AudioDoNotChange"),
            },
        };

        foreach (var device in devices)
        {
            options.Add(new AudioDeviceOption
            {
                Id = device.Id,
                Name = device.Name,
                DisplayName = FormatAudioDeviceName(device.Name, device.State),
                IsAvailable = device.State == AudioDeviceState.Active,
            });
        }

        if (!string.IsNullOrWhiteSpace(targetId) && !knownIds.Contains(targetId))
        {
            var name = string.IsNullOrWhiteSpace(targetNameFallback) ? targetId : targetNameFallback;
            options.Add(new AudioDeviceOption
            {
                Id = targetId,
                Name = name,
                DisplayName = FormatAudioUnavailable(name),
                IsAvailable = false,
            });
        }

        var choices = devices
            .Select(device => new AudioDeviceChoice
            {
                Id = device.Id,
                Name = device.Name,
                DisplayName = FormatAudioDeviceName(device.Name, device.State),
                IsAvailable = device.State == AudioDeviceState.Active,
            })
            .ToList();

        if (blacklist is not null)
        {
            foreach (var device in blacklist)
            {
                if (string.IsNullOrWhiteSpace(device.Id) || knownIds.Contains(device.Id))
                {
                    continue;
                }

                choices.Add(new AudioDeviceChoice
                {
                    Id = device.Id,
                    Name = device.Name,
                    DisplayName = FormatAudioUnavailable(
                        string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name),
                    IsAvailable = false,
                });
            }
        }

        foreach (var choice in choices)
        {
            choice.IsBlacklisted = blockedIds.Contains(choice.Id);
        }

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
                    choice.IsBlacklisted = blockedIds.Contains(choice.Id);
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
            target is not null && !string.Equals(target.Id, NoAudioDeviceId, StringComparison.Ordinal);
    }

    private static string FormatAudioDeviceName(string name, AudioDeviceState state)
    {
        var display = string.IsNullOrWhiteSpace(name) ? Localizer.Get("AudioDeviceFallback") : name;

        if (state == AudioDeviceState.Active)
        {
            return display;
        }

        var key = state switch
        {
            AudioDeviceState.Disabled => "AudioStateDisabled",
            AudioDeviceState.Unplugged => "AudioStateUnplugged",
            _ => "AudioStateNotPresent",
        };

        return $"{display} ({Localizer.Get(key)})";
    }

    private static string FormatAudioUnavailable(string name) =>
        $"{name} ({Localizer.Get("AudioStateNotPresent")})";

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

        profile.Version = 3;
        profile.Name = ProfileNameBox.Text?.Trim() ?? string.Empty;
        profile.Monitors = monitors;

        var audioTarget = AudioOutputCombo.SelectedItem as AudioDeviceOption;
        if (audioTarget is null || string.Equals(audioTarget.Id, NoAudioDeviceId, StringComparison.Ordinal))
        {
            profile.AudioDevice = null;
        }
        else
        {
            profile.AudioDevice = new AudioEndpointRef
            {
                Id = audioTarget.Id,
                Name = audioTarget.Name,
            };
        }

        var audioDeviceId = profile.AudioDevice?.Id;
        profile.AudioBlacklist = string.IsNullOrWhiteSpace(audioDeviceId)
            ? new List<AudioEndpointRef>()
            : _audioChoices
                .Where(choice => choice.IsBlacklisted &&
                                 !string.Equals(choice.Id, audioDeviceId, StringComparison.OrdinalIgnoreCase))
                .Select(choice => new AudioEndpointRef { Id = choice.Id, Name = choice.Name })
                .ToList();

        profile.CreatedUtc = DateTime.UtcNow;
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

    private sealed record RuleBuildResult(
        IReadOnlyList<GameRuleItem> Items,
        IReadOnlyDictionary<string, string> NormalizedRules);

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
        var normalized = new Dictionary<string, string>(rules.Count, StringComparer.OrdinalIgnoreCase);
        var items = new List<GameRuleItem>(rules.Count);

        foreach (var pair in rules)
        {
            var profileId = snapshot.ResolveId(pair.Value) ?? pair.Value;
            normalized[pair.Key] = profileId;
            items.Add(new GameRuleItem(
                pair.Key,
                ResolveGameDisplay(pair.Key, settings),
                snapshot.GetDisplayName(profileId) ?? profileId,
                snapshot.GetSummary(profileId)));
        }

        return new RuleBuildResult(items, normalized);
    }

    private string ResolveGameDisplay(string key, AppSettings settings)
    {
        foreach (var provider in _launchers.All)
        {
            if (provider.TryGetGameName(key, settings, out var name) && !string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }

        if (key.Contains(':'))
        {
            return key;
        }

        return Localizer.Format("ProcessSuffix", key);
    }

    private async void ExportLog_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var target = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Localizer.Get("ExportLogTitle"),
                SuggestedFileName = $"ConsoleMode-log-{DateTime.Now:yyyyMMdd-HHmmss}.log",
                DefaultExtension = "log",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Log") { Patterns = new[] { "*.log", "*.txt" } },
                },
                ShowOverwritePrompt = true,
            });

            if (target is null)
            {
                return;
            }

            var content = File.Exists(AppPaths.LogPath)
                ? await File.ReadAllTextAsync(AppPaths.LogPath)
                : string.Join(Environment.NewLine, _logLines);

            await File.WriteAllTextAsync(target.Path.LocalPath, content);
            SetStatus(Localizer.Get("LogExported"), isError: false);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to export log", ex);
            SetStatus(Localizer.Format("LogExportError", ex.Message), isError: true);
        }
    }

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
            var errorKey = await _onSteamIntroChanged(desired);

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
            await _onLanguageChanged(language);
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
            await _onThemeChanged(next);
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

        var active = _engineStatus.CurrentState.MonitoringEnabled;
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

        var isConsole = _engineStatus.CurrentState.IsConsole;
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
            await _onToggleMonitoring();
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

        await _onSave(settings, AutostartCheck.IsChecked == true);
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

        if (settings.TVControl && string.IsNullOrWhiteSpace(settings.HAToken))
        {
            error = Localizer.Get("ValidationTokenRequired");
            return false;
        }

        if (settings.TVControl && string.IsNullOrWhiteSpace(settings.HAServer))
        {
            error = Localizer.Get("ValidationServerRequired");
            return false;
        }

        error = string.Empty;
        return true;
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
            await _onGameRulesChanged(rules);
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
