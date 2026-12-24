using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using ConsoleMode.Engine;
using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Localization;
using ConsoleMode.UI;
using ConsoleMode.UI.Tray;
using ConsoleMode.UI.Views;

namespace ConsoleMode.Hosting;

public sealed class AppHost : ISettingsHost
{
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;

    private AppSettings _settings = new();
    private AudioSessionService _audio = null!;
    private ProfileStore _profiles = null!;
    private LauncherRegistry _launchers = null!;
    private SteamIntroService _steamIntro = null!;
    private ConsoleModeEngine? _engine;
    private TrayIconService? _tray;
    private LauncherSnapshotUpdater? _launcherUpdater;
    private SettingsWindowManager? _windowManager;
    private SingleInstanceListener? _singleInstance;

    public AppHost(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _desktop = desktop;
    }

    public EngineState CurrentState =>
        _engine?.CurrentState ?? new EngineState(false, EngineMode.Desktop, null, null);

    public event Action<EngineState>? StateChanged;

    public void Initialize()
    {
        var startup = AppStartup.Initialize();
        _settings = startup.Settings;
        _audio = startup.Services.Audio;
        _profiles = startup.Services.Profiles;
        _launchers = startup.Services.Launchers;
        _steamIntro = startup.Services.SteamIntro;

        _engine = new ConsoleModeEngine(_settings, _settings.GameProfiles, _profiles, _audio, _launchers);
        _engine.StateChanged += OnEngineStateChanged;

        _tray = new TrayIconService(_engine, this);
        _tray.Initialize();

        _windowManager = new SettingsWindowManager(CreateSettingsWindow);

        _engine.Start();
        _singleInstance = new SingleInstanceListener(OpenSettings);

        _launcherUpdater = new LauncherSnapshotUpdater(_launchers, () => _settings.PlaynitePath);
        _launcherUpdater.Start();

        AppLogger.Info("Console Mode started.");
    }

    public void OpenSettings() => _windowManager?.Open();

    public void ToggleSettingsWindow() => _windowManager?.Toggle();

    public void PrewarmSettingsWindow() => _windowManager?.Prewarm();

    private SettingsWindow CreateSettingsWindow()
    {
        return new SettingsWindow(
            _settings.Clone(),
            this,
            _profiles,
            _audio,
            _launchers);
    }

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

        var settingsWindow = _windowManager?.Current;
        if (settingsWindow is not null)
        {
            try
            {
                await settingsWindow.FlushPendingAutoSaveAsync().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to flush pending settings before exit", ex);
            }

            settingsWindow.CloseForShutdown();
        }

        _launcherUpdater?.Dispose();
        _singleInstance?.Dispose();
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
