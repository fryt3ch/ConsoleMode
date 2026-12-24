using System.Runtime.InteropServices;
using Avalonia.Threading;
using ConsoleMode.UI.Views;

namespace ConsoleMode.Hosting;

internal sealed class SettingsWindowManager
{
    private readonly Func<SettingsWindow> _windowFactory;
    private SettingsWindow? _window;

    public SettingsWindowManager(Func<SettingsWindow> windowFactory)
    {
        _windowFactory = windowFactory;
    }

    public SettingsWindow? Current => _window;

    public void Open()
    {
        try
        {
            if (_window is null)
            {
                CreateAndShow();
                return;
            }

            Show(_window);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to open settings window", ex);
        }
    }

    public void Toggle()
    {
        try
        {
            if (_window is null)
            {
                CreateAndShow();
                return;
            }

            if (_window.IsVisible && _window.WindowState != WindowState.Minimized)
            {
                _window.Close();
                return;
            }

            Show(_window);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to toggle settings window", ex);
        }
    }

    public void Prewarm()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_window is not null)
            {
                return;
            }

            try
            {
                EnsureWindow();
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to prewarm settings window", ex);
            }
        }, DispatcherPriority.ApplicationIdle);
    }

    private SettingsWindow EnsureWindow()
    {
        if (_window is not null)
        {
            return _window;
        }

        var window = _windowFactory();
        window.Closed += (_, _) => _window = null;
        _window = window;
        return window;
    }

    private void CreateAndShow()
    {
        var window = EnsureWindow();
        window.ShowFromHost();
        BringToFront(window);
    }

    private static void Show(SettingsWindow window)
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
}
