using Avalonia.Threading;

namespace ConsoleMode.Hosting;

internal sealed class SingleInstanceListener : IDisposable
{
    private readonly EventWaitHandle? _activationEvent;
    private readonly Thread? _activationThread;

    public SingleInstanceListener(Action onActivated)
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
                    try
                    {
                        activationEvent.WaitOne();
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch
                    {
                        return;
                    }

                    Dispatcher.UIThread.Post(onActivated);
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

    public void Dispose()
    {
        _activationEvent?.Dispose();
    }
}
