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
    private readonly ISettingsHost _host;
    private readonly ProfileStore _profiles;
    private readonly AudioSessionService _audio;
    private readonly LauncherRegistry _launchers;
    private readonly Dictionary<string, string> _allRules;
    private readonly LogBuffer _logBuffer = new();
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

    private bool _refreshingAudio;
    private bool _suppressAudioEvents;
    private List<AudioDeviceInfo> _audioDevices = new();
    private List<AudioDeviceOption> _audioOptions = new();
    private List<AudioDeviceChoice> _audioChoices = new();

    public SettingsWindow(
        AppSettings settings,
        ISettingsHost host,
        ProfileStore profiles,
        AudioSessionService audio,
        LauncherRegistry launchers)
    {
        _working = settings;
        _host = host;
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

        _host.StateChanged += OnEngineStatusChanged;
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
        _host.StateChanged -= OnEngineStatusChanged;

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

        _logBuffer.DrainQueue();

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

}
