using System.Runtime.InteropServices;
using static ConsoleMode.UI.Tray.Win32TrayInterop;

namespace ConsoleMode.UI.Tray;

internal sealed class Win32TrayIcon : IDisposable
{
    private readonly WndProcDelegate _wndProcDelegate;

    private IntPtr _hWnd;
    private IntPtr _hInstance;
    private IntPtr _hIcon;
    private IntPtr _baseIcon;
    private bool _ownsIcon;
    private bool _ownsBaseIcon;
    private bool _monitoringEnabled;
    private string _className = string.Empty;
    private string _tooltip = string.Empty;
    private uint _taskbarCreatedMessage;
    private bool _added;
    private bool _disposed;
    private bool _menuVisible;
    private long _suppressLeftUpUntil;

    public Win32TrayIcon()
    {
        _wndProcDelegate = WndProc;
    }

    public event Action? LeftClicked;

    public event Action? MiddleClicked;

    public event Action<int>? CommandInvoked;

    public Func<IReadOnlyList<Win32TrayMenuEntry>>? MenuFactory { get; set; }

    public void Show(string tooltip, bool monitoringEnabled)
    {
        _tooltip = TruncateTooltip(tooltip);
        _monitoringEnabled = monitoringEnabled;

        if (!EnsureWindow())
        {
            return;
        }

        LoadBaseIcon();
        RebuildIcon();
        AddOrUpdateIcon(add: true);
    }

    public void Update(string tooltip, bool monitoringEnabled)
    {
        var newTooltip = TruncateTooltip(tooltip);
        var tooltipChanged = !string.Equals(_tooltip, newTooltip, StringComparison.Ordinal);
        var monitoringChanged = _monitoringEnabled != monitoringEnabled;

        _tooltip = newTooltip;
        _monitoringEnabled = monitoringEnabled;

        if (_hWnd == IntPtr.Zero || !_added || (!tooltipChanged && !monitoringChanged))
        {
            return;
        }

        var previousIcon = _hIcon;
        var previousIconOwned = _ownsIcon;

        if (monitoringChanged)
        {
            if (_baseIcon == IntPtr.Zero)
            {
                LoadBaseIcon();
            }

            RebuildIcon();
        }

        UpdateIcon(add: false);

        if (previousIcon != _hIcon)
        {
            DestroyIconIfOwned(previousIcon, previousIconOwned);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_hWnd != IntPtr.Zero && _added)
        {
            var data = CreateIconData();
            _ = Shell_NotifyIconW(NIM_DELETE, ref data);
            _added = false;
        }

        if (_hWnd != IntPtr.Zero)
        {
            _ = DestroyWindow(_hWnd);
            _hWnd = IntPtr.Zero;
        }

        if (!string.IsNullOrEmpty(_className) && _hInstance != IntPtr.Zero)
        {
            _ = UnregisterClassW(_className, _hInstance);
        }

        DestroyIconIfOwned(_hIcon, _ownsIcon && _hIcon != _baseIcon);
        DestroyIconIfOwned(_baseIcon, _ownsBaseIcon);

        _hIcon = IntPtr.Zero;
        _baseIcon = IntPtr.Zero;
        _ownsIcon = false;
        _ownsBaseIcon = false;
    }

    private bool EnsureWindow()
    {
        if (_hWnd != IntPtr.Zero)
        {
            return true;
        }

        _hInstance = GetModuleHandleW(null);
        _className = $"ConsoleModeTray_{Environment.ProcessId}";

        var wndClass = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = _hInstance,
            lpszClassName = _className,
        };

        if (RegisterClassExW(ref wndClass) == 0)
        {
            AppLogger.Error($"Failed to register tray window class (error {Marshal.GetLastWin32Error()}).");
            return false;
        }

        _hWnd = CreateWindowExW(
            0,
            _className,
            string.Empty,
            0,
            0,
            0,
            0,
            0,
            IntPtr.Zero,
            IntPtr.Zero,
            _hInstance,
            IntPtr.Zero);

        if (_hWnd == IntPtr.Zero)
        {
            AppLogger.Error($"Failed to create tray window (error {Marshal.GetLastWin32Error()}).");
            _ = UnregisterClassW(_className, _hInstance);
            return false;
        }

        _taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
        return true;
    }

    private void LoadBaseIcon()
    {
        if (_baseIcon != IntPtr.Zero)
        {
            return;
        }

        var processPath = Environment.ProcessPath;

        if (!string.IsNullOrWhiteSpace(processPath))
        {
            var smallIcons = new IntPtr[1];
            var extracted = ExtractIconExW(processPath, 0, null, smallIcons, 1);

            if (extracted > 0 && smallIcons[0] != IntPtr.Zero)
            {
                _baseIcon = smallIcons[0];
                _ownsBaseIcon = true;
                return;
            }
        }

        _baseIcon = LoadIconW(IntPtr.Zero, (IntPtr)IDI_APPLICATION);
        _ownsBaseIcon = false;
    }

    private void RebuildIcon()
    {
        var composite = TrayIconRenderer.CreateCompositeIcon(_baseIcon, _monitoringEnabled);

        if (composite != IntPtr.Zero)
        {
            _hIcon = composite;
            _ownsIcon = true;
            return;
        }

        _hIcon = _baseIcon;
        _ownsIcon = false;
    }

    private static void DestroyIconIfOwned(IntPtr icon, bool owned)
    {
        if (owned && icon != IntPtr.Zero)
        {
            _ = DestroyIcon(icon);
        }
    }

    private void AddOrUpdateIcon(bool add)
    {
        var data = CreateIconData();
        var success = Shell_NotifyIconW(add ? NIM_ADD : NIM_MODIFY, ref data);

        if (!success && add)
        {
            success = Shell_NotifyIconW(NIM_MODIFY, ref data);
        }

        if (success)
        {
            _added = true;
        }
        else
        {
            AppLogger.Error($"Failed to add the tray icon (error {Marshal.GetLastWin32Error()}).");
        }
    }

    private void UpdateIcon(bool add)
    {
        var data = CreateIconData();
        var success = Shell_NotifyIconW(add ? NIM_ADD : NIM_MODIFY, ref data);

        if (!success && add)
        {
            success = Shell_NotifyIconW(NIM_MODIFY, ref data);
        }

        if (!success)
        {
            AppLogger.Error($"Failed to update the tray icon (error {Marshal.GetLastWin32Error()}).");
        }
    }

    private NOTIFYICONDATAW CreateIconData()
    {
        return new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hWnd,
            uID = NID_ID,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon,
            szTip = _tooltip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty,
        };
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage)
            {
                _added = false;
                AddOrUpdateIcon(add: true);
                return IntPtr.Zero;
            }

            if (msg == WM_TRAYICON)
            {
                var mouseMessage = (uint)lParam.ToInt64() & 0xFFFF;

                switch (mouseMessage)
                {
                    case WM_LBUTTONDOWN:
                        break;
                    case WM_LBUTTONUP:
                        HandleLeftButtonUp();
                        break;
                    case WM_LBUTTONDBLCLK:
                        _suppressLeftUpUntil = Environment.TickCount64 + GetDoubleClickDelay();
                        break;
                    case WM_MBUTTONDOWN:
                        break;
                    case WM_MBUTTONUP:
                        MiddleClicked?.Invoke();
                        break;
                    case WM_MBUTTONDBLCLK:
                        break;
                    case WM_RBUTTONDOWN:
                        break;
                    case WM_RBUTTONUP:
                        if (_menuVisible)
                        {
                            _ = EndMenu();
                        }
                        else
                        {
                            ShowMenu();
                        }

                        break;
                }

                return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Tray window procedure failed", ex);
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void HandleLeftButtonUp()
    {
        var now = Environment.TickCount64;

        if (now < _suppressLeftUpUntil)
        {
            _suppressLeftUpUntil = 0;
            return;
        }

        LeftClicked?.Invoke();
    }

    private static int GetDoubleClickDelay() =>
        Math.Max(200, (int)GetDoubleClickTime()) + 50;

    private void ShowMenu()
    {
        if (_hWnd == IntPtr.Zero || MenuFactory is null || _menuVisible)
        {
            return;
        }

        var entries = MenuFactory();
        if (entries.Count == 0)
        {
            return;
        }

        _menuVisible = true;

        try
        {
            var command = Win32TrayMenu.Show(_hWnd, entries);
            if (command != 0)
            {
                CommandInvoked?.Invoke(command);
            }
        }
        finally
        {
            _menuVisible = false;
        }
    }

    private static string TruncateTooltip(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.Length <= 127 ? text : text[..127];
    }
}
