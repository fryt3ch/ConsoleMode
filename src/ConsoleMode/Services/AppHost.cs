using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Localization;
using ConsoleMode.UI.Tray;
using ConsoleMode.Views;

namespace ConsoleMode.Services;

public sealed class AppHost : IEngineStatusProvider
{
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;

    private AppSettings _settings = new();
    private AudioSessionService _audio = null!;
    private ProfileStore _profiles = null!;
    private LauncherRegistry _launchers = null!;
    private SteamIntroService _steamIntro = null!;
    private ConsoleModeEngine? _engine;
    private TrayIconService? _tray;
    private SettingsWindow? _settingsWindow;
    private LauncherSnapshotUpdater? _launcherUpdater;
    private EventWaitHandle? _activationEvent;
    private Thread? _activationThread;

    public AppHost(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _desktop = desktop;
    }

    public EngineState CurrentState =>
        _engine?.CurrentState ?? new EngineState(false, EngineMode.Desktop, null, null);

    public event Action<EngineState>? StateChanged;

    public void Initialize()
    {
        AppPaths.MigrateLegacyIfNeeded();
        AppPaths.EnsureCreated();
        if (AppPaths.MigratedLegacy)
        {
            AppLogger.Info($"Migrated application data from '{AppPaths.LegacyRoot}' to '{AppPaths.Root}'.");
        }

        if (!string.IsNullOrWhiteSpace(AppPaths.MigrationError))
        {
            AppLogger.Warn($"Failed to migrate some application data from '{AppPaths.LegacyRoot}': {AppPaths.MigrationError}");
        }

        _settings = SettingsStore.Load();
        AutostartService.MigrateLegacy();
        AutostartService.EnsureHiddenArgument();
        Localizer.Instance.SetLanguage(_settings.Language);
        ThemeService.Apply(_settings.Theme);
        AppLogger.Info($"UI language: {Localizer.Instance.Language}, theme: {_settings.Theme}.");

        _audio = new AudioSessionService();
        _profiles = new ProfileStore(audio: _audio);

        var steamScanner = new SteamGameScanner();
        var playniteScanner = new PlayniteGameScanner();
        _launchers = new LauncherRegistry(steamScanner, playniteScanner);
        _steamIntro = new SteamIntroService(steamScanner);

        var startupSettings = _settings.Clone();
        _ = Task.Run(() => _steamIntro.ApplyStartupState(startupSettings.DisableBigPictureIntro));

        _profiles.MigrateLegacyProfiles();

        var settingsChanged = _profiles.EnsureDesktopProfile(_settings);
        if (_profiles.NormalizeSettingsReferences(_settings))
        {
            settingsChanged = true;
        }

        if (settingsChanged)
        {
            SettingsStore.Save(_settings);
        }

        _profiles.LockDesktopProfile();

        var willEnterConsole =
            _settings.MonitoringEnabled &&
            _settings.AutoSwitch &&
            _profiles.Exists(_settings.ConsoleMode) &&
            XInput.IsControllerConnected();
        if (_settings.ApplyDesktopOnStart && !willEnterConsole)
        {
            _ = Task.Run(() =>
            {
                if (_profiles.ApplyDesktopIfNeeded(out var error))
                {
                    AppLogger.Info("Applied Desktop profile on startup.");
                }
                else if (!string.IsNullOrWhiteSpace(error) &&
                         !string.Equals(error, "ProfileNotFound", StringComparison.Ordinal))
                {
                    AppLogger.Warn($"Failed to apply Desktop profile on startup: {error}");
                }
            });
        }

        _engine = new ConsoleModeEngine(_settings, _settings.GameProfiles, _profiles, _audio, _launchers);
        _engine.StateChanged += OnEngineStateChanged;

        _tray = new TrayIconService(_engine, this);
        _tray.Initialize();

        _engine.Start();
        StartActivationListener();

        _launcherUpdater = new LauncherSnapshotUpdater(_launchers, () => _settings.PlaynitePath);
        _launcherUpdater.Start();

        AppLogger.Info("Console Mode started.");
    }

    private void StartActivationListener()
    {
        try
        {
            var activationEvent = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                SingleInstanceActivation.EventName);
            _activationEvent = activationEvent;

            _activationThread = new Thread(() =>
            {
                while (true)
                {
                    activationEvent.WaitOne();
                    Dispatcher.UIThread.Post(OpenSettings);
                }
            })
            {
                IsBackground = true,
                Name = "Settings activation listener",
            };

            _activationThread.Start();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to start settings activation listener", ex);
        }
    }

    public void OpenSettings()
    {
        try
        {
            if (_settingsWindow is null)
            {
                CreateSettingsWindow();
                return;
            }

            ShowSettingsWindow(_settingsWindow);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to open settings window", ex);
        }
    }

    public void ToggleSettingsWindow()
    {
        try
        {
            if (_settingsWindow is null)
            {
                CreateSettingsWindow();
                return;
            }

            if (_settingsWindow.IsVisible && _settingsWindow.WindowState != WindowState.Minimized)
            {
                _settingsWindow.Close();
                return;
            }

            ShowSettingsWindow(_settingsWindow);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to toggle settings window", ex);
        }
    }

    public void PrewarmSettingsWindow()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_settingsWindow is not null)
            {
                return;
            }

            try
            {
                EnsureSettingsWindow();
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to prewarm settings window", ex);
            }
        }, DispatcherPriority.ApplicationIdle);
    }

    private SettingsWindow EnsureSettingsWindow()
    {
        if (_settingsWindow is not null)
        {
            return _settingsWindow;
        }

        var window = new SettingsWindow(
            _settings.Clone(),
            ApplySettingsAsync,
            SetLanguageAsync,
            SetThemeAsync,
            ToggleMonitoringAsync,
            SaveGameRulesAsync,
            SetSteamIntroAsync,
            this,
            _profiles,
            _audio,
            _launchers);

        window.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow = window;
        return window;
    }

    private void CreateSettingsWindow()
    {
        var window = EnsureSettingsWindow();
        window.ShowFromHost();
        BringToFront(window);
    }

    private static void ShowSettingsWindow(SettingsWindow window)
    {
        window.ShowFromHost();
        BringToFront(window);
    }

    private static void BringToFront(SettingsWindow window)
    {
        window.Activate();

        var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle != IntPtr.Zero && SetForegroundWindow(handle))
        {
            return;
        }

        window.Topmost = true;
        window.Activate();
        Dispatcher.UIThread.Post(() => window.Topmost = false);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public async Task ApplySettingsAsync(AppSettings settings, bool autostart)
    {
        var currentAutostart = await Task.Run(AutostartService.IsEnabled).ConfigureAwait(true);
        if (autostart != currentAutostart)
        {
            await Task.Run(() => AutostartService.SetEnabled(autostart)).ConfigureAwait(true);
        }

        if (_engine is not null)
        {
            settings.MonitoringEnabled = _engine.CurrentState.MonitoringEnabled;
        }

        var previousLauncher = _settings.Launcher;
        var launcherChanged = !string.Equals(
            LauncherRegistry.Normalize(previousLauncher),
            LauncherRegistry.Normalize(settings.Launcher),
            StringComparison.Ordinal);

        await SettingsStore.SaveAsync(settings).ConfigureAwait(true);
        _settings = settings;

        if (launcherChanged)
        {
            ApplyLauncherStartupState(settings);
        }

        ThemeService.Apply(settings.Theme);

        var language = Localizer.Normalize(settings.Language);
        if (!string.Equals(Localizer.Instance.Language, language, StringComparison.Ordinal))
        {
            Localizer.Instance.SetLanguage(language);
        }

        if (_engine is not null)
        {
            if (launcherChanged)
            {
                await _engine.RestartAsync(settings, settings.GameProfiles).ConfigureAwait(true);
            }
            else
            {
                await _engine.UpdateSettingsAsync(settings, settings.GameProfiles).ConfigureAwait(true);
            }

            _tray?.UpdateState(_engine.CurrentState);
        }

        AppLogger.Info("Settings applied.");
    }

    private void ApplyLauncherStartupState(AppSettings settings)
    {
        _ = Task.Run(() => _steamIntro.ApplyStartupState(settings.DisableBigPictureIntro));
    }

    public Task<string?> SetSteamIntroAsync(bool enabled)
    {
        return Task.Run(() =>
        {
            if (_steamIntro.TrySetEnabled(enabled, out var errorKey))
            {
                return (string?)null;
            }

            return errorKey ?? (enabled ? "SteamIntroEnableFailed" : "SteamIntroRestoreFailed");
        });
    }

    public async Task SaveGameRulesAsync(Dictionary<string, string> rules)
    {
        _settings.GameProfiles = new Dictionary<string, string>(rules, StringComparer.OrdinalIgnoreCase);

        if (_engine is not null)
        {
            await _engine.UpdateRulesAsync(_settings.GameProfiles).ConfigureAwait(true);
        }

        await SettingsStore.SaveAsync(_settings).ConfigureAwait(true);
        AppLogger.Info("Game profile rules saved.");
    }

    public async Task SetLanguageAsync(string language)
    {
        language = Localizer.Normalize(language);
        _settings.Language = language;

        Localizer.Instance.SetLanguage(language);
        _tray?.RefreshLocalization();

        await SettingsStore.SaveAsync(_settings).ConfigureAwait(true);
        AppLogger.Info($"Language set to {language}.");
    }

    public async Task SetThemeAsync(string theme)
    {
        theme = ThemeService.Normalize(theme);
        _settings.Theme = theme;

        ThemeService.Apply(theme);

        await SettingsStore.SaveAsync(_settings).ConfigureAwait(true);
        AppLogger.Info($"Theme set to {theme}.");
    }

    public async Task ToggleMonitoringAsync()
    {
        if (_engine is null)
        {
            return;
        }

        var enabled = !_engine.CurrentState.MonitoringEnabled;
        await _engine.SetMonitoringEnabledAsync(enabled).ConfigureAwait(true);

        _settings.MonitoringEnabled = enabled;
        await SettingsStore.SaveAsync(_settings).ConfigureAwait(true);
        _tray?.UpdateState(_engine.CurrentState);
    }

    public async Task SwitchModeAsync()
    {
        if (_engine is null)
        {
            return;
        }

        try
        {
            await _engine.SwitchModeAsync().ConfigureAwait(true);
            _tray?.UpdateState(_engine.CurrentState);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to switch mode", ex);
        }
    }

    public async Task ExitAsync()
    {
        AppLogger.Info("Exit requested.");
        try
        {
            if (_engine is not null)
            {
                await _engine.StopAsync().ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Error while stopping engine", ex);
        }

        _profiles.UnlockDesktopProfile();

        if (_settingsWindow is not null)
        {
            try
            {
                await _settingsWindow.FlushPendingAutoSaveAsync().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to flush pending settings before exit", ex);
            }

            _settingsWindow.CloseForShutdown();
        }

        _launcherUpdater?.Dispose();
        _tray?.Dispose();
        AppLogger.Flush(TimeSpan.FromSeconds(2));
        _desktop.Shutdown();
    }

    private void OnEngineStateChanged(EngineState state)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _tray?.UpdateState(state);
            StateChanged?.Invoke(state);
        });
    }
}
