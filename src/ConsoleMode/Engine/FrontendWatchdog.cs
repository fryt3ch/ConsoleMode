using ConsoleMode.Core;

namespace ConsoleMode.Engine;

internal sealed class FrontendWatchdog
{
    private readonly Func<DateTime> _now;

    private bool _frontendSeen;
    private DateTime? _frontendMissingStart;
    private bool _frontendWaitLogged;

    public FrontendWatchdog(Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.Now);
    }

    public void Reset()
    {
        _frontendSeen = false;
        _frontendMissingStart = null;
        _frontendWaitLogged = false;
    }

    public void ClearGraceTimers()
    {
        _frontendMissingStart = null;
        _frontendWaitLogged = false;
    }

    public bool Tick(AppSettings settings, ILauncherProvider launcher, EngineMode mode)
    {
        if (!launcher.RequiresFrontend(settings) || mode != EngineMode.Console)
        {
            return false;
        }

        if (launcher.IsConsoleFrontendRunning(settings))
        {
            _frontendSeen = true;
            _frontendMissingStart = null;
            _frontendWaitLogged = false;
            return false;
        }

        if (!_frontendSeen && launcher.IsRunning(settings))
        {
            _frontendMissingStart = null;
            _frontendWaitLogged = false;
            return false;
        }

        var now = _now();
        _frontendMissingStart ??= now;
        var grace = _frontendSeen ? launcher.FrontendCloseGrace : launcher.FrontendStartupGrace;
        var missingFor = now - _frontendMissingStart.Value;

        if (missingFor >= grace)
        {
            AppLogger.Info($"{launcher.DisplayName} closed - switching to Desktop Mode.");
            return true;
        }

        if (!_frontendWaitLogged)
        {
            _frontendWaitLogged = true;
            AppLogger.Info(
                $"Waiting for {launcher.DisplayName} frontend (grace {Math.Max(1, Math.Round(grace.TotalSeconds))}s)...");
        }

        return false;
    }
}
