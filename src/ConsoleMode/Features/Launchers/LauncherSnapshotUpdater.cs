using ConsoleMode.Features.Launchers.Playnite;

namespace ConsoleMode.Features.Launchers;

public sealed class LauncherSnapshotUpdater : IDisposable
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);

    private readonly CancellationTokenSource _cts = new();
    private readonly LauncherRegistry _launchers;
    private readonly Func<string> _playnitePathProvider;
    private Task? _loopTask;
    private bool _disposed;

    public LauncherSnapshotUpdater(LauncherRegistry launchers, Func<string> playnitePathProvider)
    {
        _launchers = launchers;
        _playnitePathProvider = playnitePathProvider;
    }

    public void Start()
    {
        if (_loopTask is not null || _disposed)
        {
            return;
        }

        _loopTask = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        _cts.Dispose();
    }

    private async Task LoopAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(StartupDelay, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!token.IsCancellationRequested)
        {
            await RefreshOnceAsync(token).ConfigureAwait(false);

            try
            {
                await Task.Delay(RefreshInterval, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RefreshOnceAsync(CancellationToken token)
    {
        try
        {
            await Task.Run(() => _launchers.Steam.ScanCached(), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Background Steam snapshot refresh failed", ex);
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var settings = new AppSettings
            {
                PlaynitePath = _playnitePathProvider() ?? string.Empty,
            };

            await Task.Run(() => _launchers.Playnite.ScanLibrary(settings), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // expected on shutdown
        }
        catch (Exception ex)
        {
            AppLogger.Error("Background Playnite snapshot refresh failed", ex);
        }
    }
}
