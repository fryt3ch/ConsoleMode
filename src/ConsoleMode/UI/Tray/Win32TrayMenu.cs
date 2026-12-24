using System.Runtime.InteropServices;
using static ConsoleMode.UI.Tray.Win32TrayInterop;

namespace ConsoleMode.UI.Tray;

internal readonly record struct Win32TrayMenuEntry(
    string Text,
    int CommandId,
    bool IsChecked = false,
    bool IsSeparator = false,
    bool IsEnabled = true);

internal static class Win32TrayMenu
{
    public static int Show(IntPtr hWnd, IReadOnlyList<Win32TrayMenuEntry> entries)
    {
        if (hWnd == IntPtr.Zero || entries.Count == 0)
        {
            return 0;
        }

        var hMenu = CreatePopupMenu();
        if (hMenu == IntPtr.Zero)
        {
            return 0;
        }

        try
        {
            foreach (var entry in entries)
            {
                if (entry.IsSeparator)
                {
                    _ = AppendMenuW(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
                    continue;
                }

                var flags = MF_STRING;

                if (entry.IsChecked)
                {
                    flags |= MF_CHECKED;
                }

                if (!entry.IsEnabled)
                {
                    flags |= MF_GRAYED;
                }

                _ = AppendMenuW(
                    hMenu,
                    flags,
                    new UIntPtr((uint)entry.CommandId),
                    entry.Text);
            }

            var (x, y) = GetMenuAnchor(hWnd);

            _ = SetForegroundWindow(hWnd);

            var command = TrackPopupMenuEx(
                hMenu,
                TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTALIGN | TPM_BOTTOMALIGN,
                x,
                y,
                hWnd,
                IntPtr.Zero);

            _ = PostMessageW(hWnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            return command;
        }
        finally
        {
            _ = DestroyMenu(hMenu);
        }
    }

    private static (int X, int Y) GetMenuAnchor(IntPtr hWnd)
    {
        var identifier = new NOTIFYICONIDENTIFIER
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
            hWnd = hWnd,
            uID = NID_ID,
        };

        if (Shell_NotifyIconGetRect(ref identifier, out var rect) == 0 &&
            rect.Right > rect.Left &&
            rect.Bottom > rect.Top)
        {
            return (rect.Right, rect.Top);
        }

        return GetCursorPos(out var point)
            ? (point.X, point.Y)
            : (0, 0);
    }
}
