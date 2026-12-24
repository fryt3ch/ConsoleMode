using ConsoleMode.Engine;
using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Features.Tv;
using ConsoleMode.Infrastructure;

namespace ConsoleMode.Services;

public sealed class ConsoleModeEngine : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly AudioSessionService _audio;
    private readonly LauncherRegistry _launchers;
    private readonly GameProfileTracker _gameProfiles;
    private readonly FrontendWatchdog _frontendWatchdog;
    private readonly WinHoldOverride _winHoldOverride;
    private readonly ModeTransitionCoordinator _transitions;

    private AppSettings _settings;
    private ILauncherProvider _launcher;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    private EngineMode _mode = EngineMode.Desktop;
    private bool _monitoringEnabled;
    private bool _manualOverride;
    private bool _announcedController;
    private DateTime? _disconnectStart;
    private DateTime _lastConsoleAttempt = DateTime.MinValue;

    private EngineState _state;
    private bool _disposed;

    public ConsoleModeEngine(
        AppSettings settings,
        Dictionary<string, string> rules,
        ProfileStore profiles,
        AudioSessionService audio,
        LauncherRegistry launchers)
    {
        _settings = settings;
        _audio = audio;
        _launchers = launchers;
        _launcher = _launchers.Get(settings.Launcher);
        _monitoringEnabled = settings.MonitoringEnabled;

        _gameProfiles = new GameProfileTracker(profiles);
        _frontendWatchdog = new FrontendWatchdog();
        _winHoldOverride = new WinHoldOverride();
        _transitions = new ModeTransitionCoordinator(profiles, new TvController(), audio);
        _gameProfiles.UpdateRules(rules);

        _state = new EngineState(_monitoringEnabled, EngineMode.Desktop, null, null);
    }

    public event Action<EngineState>? StateChanged;

    public EngineState CurrentState => _state;

    public void Start()
    {
        if (_loopTask is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        AppLogger.Info("Engine started.");
        _loopTask = Task.Run(() => LoopAsync(token), token);
        PublishState();
    }

    public async Task StopAsync()
    {
        if (_cts is null)
        {
            return;
        }

        AppLogger.Info("Engine stopping.");
        _launcher.CancelPending();
        _cts.Cancel();

        try
        {
            if (_loopTask is not null)
            {
                await _loopTask.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // expected
        }
        catch (Exception ex)
        {
            AppLogger.Error("Engine loop stopped with an error", ex);
        }
        finally
        {
            _loopTask = null;
            _cts.Dispose();
            _cts = null;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_mode == EngineMode.Console)
            {
                await EnterDesktopCoreAsync("shutdown", CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }

        AppLogger.Info("Engine stopped.");
    }

    public async Task RestartAsync(AppSettings settings, Dictionary<string, string> rules)
    {
        await StopAsync().ConfigureAwait(false);

        _settings = settings;
        _launcher = _launchers.Get(settings.Launcher);
        _monitoringEnabled = settings.MonitoringEnabled;
        _mode = EngineMode.Desktop;

        _gameProfiles.Reset();
        _frontendWatchdog.Reset();
        _winHoldOverride.Reset();
        _transitions.Reset();
        _manualOverride = false;
        _announcedController = false;
        _disconnectStart = null;

        _launcher.CancelPending();
        _audio.ClearPending();
        _gameProfiles.UpdateRules(rules);

        Start();
    }

    public async Task UpdateSettingsAsync(AppSettings settings, Dictionary<string, string> rules)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _settings = settings;
            _launcher = _launchers.Get(settings.Launcher);
            _monitoringEnabled = settings.MonitoringEnabled;
            _transitions.ResetConsoleProfileWarning();
            _gameProfiles.UpdateRules(rules);
        }
        finally
        {
            _gate.Release();
        }

        PublishState();
    }

    public async Task UpdateRulesAsync(Dictionary<string, string> rules)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _gameProfiles.UpdateRules(rules);
        }
        finally
        {
            _gate.Release();
        }

        AppLogger.Info("Game profile rules updated.");
    }

    public async Task SetMonitoringEnabledAsync(bool enabled)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_monitoringEnabled == enabled)
            {
                return;
            }

            _monitoringEnabled = enabled;
            _disconnectStart = null;
            _winHoldOverride.Reset();
            _announcedController = false;
            _manualOverride = false;
            _transitions.ResetConsoleProfileWarning();
            _frontendWatchdog.ClearGraceTimers();

            if (!enabled && _mode == EngineMode.Console)
            {
                await EnterDesktopCoreAsync("monitoring disabled", CancellationToken.None).ConfigureAwait(false);
            }

            AppLogger.Info(enabled ? "Monitoring enabled." : "Monitoring disabled.");
        }
        finally
        {
            _gate.Release();
        }

        PublishState();
    }

    public async Task SwitchModeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_mode == EngineMode.Console)
            {
                await EnterDesktopCoreAsync("manual switch", CancellationToken.None).ConfigureAwait(false);
                _manualOverride = true;
            }
            else
            {
                _lastConsoleAttempt = DateTime.Now;
                var entered = await EnterConsoleCoreAsync("manual switch", CancellationToken.None).ConfigureAwait(false);
                _manualOverride = !entered;
            }
        }
        finally
        {
            _gate.Release();
        }

        PublishState();
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        var tick = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (_monitoringEnabled)
                    {
                        await TickAsync(heavy: tick % 5 == 0, cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    _gate.Release();
                }

                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Engine tick failed", ex);
                try
                {
                    await Task.Delay(500, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            tick++;
        }
    }

    private async Task TickAsync(bool heavy, CancellationToken cancellationToken)
    {
        if (heavy &&
            await _gameProfiles.UpdateAsync(_settings, _launcher, _mode, cancellationToken).ConfigureAwait(false))
        {
            PublishState();
        }

        if (_mode == EngineMode.Console)
        {
            _audio.ProcessPending();
        }

        if (_winHoldOverride.Tick(_settings, _mode == EngineMode.Console))
        {
            await EnterDesktopCoreAsync("win override", cancellationToken).ConfigureAwait(false);
            _manualOverride = true;
            PublishState();
        }

        if (_frontendWatchdog.Tick(_settings, _launcher, _mode))
        {
            await EnterDesktopCoreAsync("launcher closed", cancellationToken).ConfigureAwait(false);
            _frontendWatchdog.Reset();
            _manualOverride = false;
            PublishState();
        }

        var connected = XInput.IsControllerConnected();

        if (_manualOverride)
        {
            if (!connected)
            {
                AppLogger.Info("Manual override cleared - ready for next connect.");
                _manualOverride = false;
            }
            else if (XInput.IsGuideButtonPressed())
            {
                AppLogger.Info("Guide button detected - entering Console Mode.");
                if (await TryEnterConsoleAsync("guide", cancellationToken).ConfigureAwait(false))
                {
                    _disconnectStart = null;
                    _manualOverride = false;
                }
            }

            return;
        }

        if (connected)
        {
            if (_disconnectStart is not null)
            {
                var wasGone = Math.Round((DateTime.Now - _disconnectStart.Value).TotalSeconds, 0);
                AppLogger.Info($"Controller reconnected after {wasGone}s.");
                _disconnectStart = null;
                _announcedController = false;
            }

            if (!_announcedController)
            {
                AppLogger.Info(_settings.AutoSwitch
                    ? "Controller detected - entering Console Mode."
                    : "Controller detected - press Guide button to enter Console Mode.");
                _announcedController = true;
            }

            if (_mode != EngineMode.Console)
            {
                if (_settings.AutoSwitch)
                {
                    await TryEnterConsoleAsync("auto", cancellationToken).ConfigureAwait(false);
                }
                else if (XInput.IsGuideButtonPressed())
                {
                    AppLogger.Info("Guide button detected - entering Console Mode.");
                    await TryEnterConsoleAsync("guide", cancellationToken).ConfigureAwait(false);
                }
            }
        }
        else
        {
            _announcedController = false;
            _transitions.ResetConsoleProfileWarning();

            if (_mode == EngineMode.Console)
            {
                if (_disconnectStart is null)
                {
                    _disconnectStart = DateTime.Now;
                    AppLogger.Info($"Controller disconnected - waiting {_settings.GracePeriodSeconds}s before switching...");
                }
                else if ((DateTime.Now - _disconnectStart.Value).TotalSeconds >= _settings.GracePeriodSeconds)
                {
                    AppLogger.Info("Grace period expired - switching to Desktop Mode.");
                    await EnterDesktopCoreAsync("grace period", cancellationToken).ConfigureAwait(false);
                    _disconnectStart = null;
                    _announcedController = false;
                    PublishState();
                }
            }
        }
    }

    private async Task<bool> TryEnterConsoleAsync(string reason, CancellationToken cancellationToken)
    {
        if ((DateTime.Now - _lastConsoleAttempt).TotalSeconds < 3)
        {
            return false;
        }

        _lastConsoleAttempt = DateTime.Now;
        return await EnterConsoleCoreAsync(reason, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> EnterConsoleCoreAsync(string reason, CancellationToken cancellationToken)
    {
        AppLogger.Info($"Entering Console Mode ({reason}).");
        _launcher.CancelPending();
        _frontendWatchdog.Reset();
        _gameProfiles.Reset();

        if (!await _transitions.EnterConsoleAsync(_settings, _launcher, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        _mode = EngineMode.Console;
        PublishState();
        AppLogger.Info("Console Mode enabled.");
        return true;
    }

    private async Task EnterDesktopCoreAsync(string reason, CancellationToken cancellationToken)
    {
        AppLogger.Info($"Entering Desktop Mode ({reason}).");
        _gameProfiles.Reset();
        _frontendWatchdog.Reset();

        await _transitions.EnterDesktopAsync(_settings, _launcher, cancellationToken).ConfigureAwait(false);

        _mode = EngineMode.Desktop;
        PublishState();
        AppLogger.Info("Desktop Mode enabled.");
    }

    private void PublishState()
    {
        var state = new EngineState(
            _monitoringEnabled,
            _mode,
            _gameProfiles.GameProfileName,
            _gameProfiles.GameKey);
        if (state == _state)
        {
            return;
        }

        _state = state;
        try
        {
            StateChanged?.Invoke(state);
        }
        catch (Exception ex)
        {
            AppLogger.Error("StateChanged handler failed", ex);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}
