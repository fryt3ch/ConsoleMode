using ConsoleMode.Core;

namespace ConsoleMode.Engine;

internal sealed class WinHoldOverride
{
    private readonly Func<bool> _isWinHeld;
    private readonly Func<DateTime> _now;

    private DateTime? _holdStart;
    private int _lastShown = -1;

    public WinHoldOverride(Func<bool>? isWinHeld = null, Func<DateTime>? now = null)
    {
        _isWinHeld = isWinHeld ?? NativeKeys.IsWinHeld;
        _now = now ?? (() => DateTime.Now);
    }

    public void Reset()
    {
        _holdStart = null;
        _lastShown = -1;
    }

    public bool Tick(AppSettings settings, bool consoleMode)
    {
        var winHeld = _isWinHeld();

        if (winHeld && consoleMode)
        {
            if (_holdStart is null)
            {
                _holdStart = _now();
                _lastShown = -1;
                AppLogger.Info($"Win key held - release after {settings.WinHoldSeconds}s to exit Console Mode.");
            }
            else
            {
                var remaining = settings.WinHoldSeconds -
                                (int)Math.Floor((_now() - _holdStart.Value).TotalSeconds);
                if (remaining != _lastShown && remaining > 0)
                {
                    _lastShown = remaining;
                    AppLogger.Info($"Win override in {remaining}...");
                }
            }
        }
        else if (_holdStart is not null)
        {
            var heldFor = Math.Round((_now() - _holdStart.Value).TotalSeconds, 1);
            if (heldFor < settings.WinHoldSeconds)
            {
                AppLogger.Info($"Win released after {heldFor}s - cancelled.");
            }

            _holdStart = null;
            _lastShown = -1;
        }

        if (!consoleMode ||
            _holdStart is null ||
            (_now() - _holdStart.Value).TotalSeconds < settings.WinHoldSeconds)
        {
            return false;
        }

        AppLogger.Info("Win override triggered - exiting Console Mode.");
        _holdStart = null;
        _lastShown = -1;
        return true;
    }
}
