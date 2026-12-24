using System.Runtime.InteropServices;

namespace ConsoleMode.UI.Tray;

internal static class TrayIconRenderer
{
    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;

    public static IntPtr CreateCompositeIcon(IntPtr baseIcon, bool monitoringEnabled)
    {
        if (baseIcon == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        try
        {
            if (!TryReadIconPixels(baseIcon, out var width, out var pixels))
            {
                return IntPtr.Zero;
            }

            TrayIconBadgeRenderer.DrawBadge(width, pixels, monitoringEnabled);
            return CreateIconFromPixels(width, pixels);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to render the tray icon badge", ex);
            return IntPtr.Zero;
        }
    }

    private static bool TryReadIconPixels(IntPtr icon, out int size, out byte[] pixels)
    {
        size = 0;
        pixels = [];

        if (!GetIconInfo(icon, out var iconInfo))
        {
            return false;
        }

        try
        {
            if (iconInfo.hbmColor == IntPtr.Zero)
            {
                return false;
            }

            if (GetObjectW(iconInfo.hbmColor, Marshal.SizeOf<BITMAP>(), out var bitmap) == 0)
            {
                return false;
            }

            if (bitmap.bmWidth <= 0 ||
                bitmap.bmWidth != bitmap.bmHeight ||
                bitmap.bmWidth > 256 ||
                bitmap.bmBitsPixel != 32)
            {
                return false;
            }

            size = bitmap.bmWidth;
            var buffer = new byte[size * size * 4];
            var header = CreateBitmapInfoHeader(size, bottomUp: false);

            var hdc = GetDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero)
            {
                return false;
            }

            int lines;
            try
            {
                lines = GetDIBits(
                    hdc,
                    iconInfo.hbmColor,
                    0,
                    (uint)size,
                    buffer,
                    ref header,
                    DIB_RGB_COLORS);
            }
            finally
            {
                _ = ReleaseDC(IntPtr.Zero, hdc);
            }

            if (lines != size)
            {
                return false;
            }

            var hasAlpha = false;
            for (var i = 3; i < buffer.Length; i += 4)
            {
                if (buffer[i] != 0)
                {
                    hasAlpha = true;
                    break;
                }
            }

            if (!hasAlpha)
            {
                return false;
            }

            pixels = buffer;
            return true;
        }
        finally
        {
            if (iconInfo.hbmColor != IntPtr.Zero)
            {
                _ = DeleteObject(iconInfo.hbmColor);
            }

            if (iconInfo.hbmMask != IntPtr.Zero)
            {
                _ = DeleteObject(iconInfo.hbmMask);
            }
        }
    }

    private static IntPtr CreateIconFromPixels(int size, byte[] pixels)
    {
        var header = CreateBitmapInfoHeader(size, bottomUp: false);

        var hdc = GetDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var colorBitmap = IntPtr.Zero;
        var maskBitmap = IntPtr.Zero;

        try
        {
            colorBitmap = CreateDIBSection(
                hdc,
                ref header,
                DIB_RGB_COLORS,
                out var bits,
                IntPtr.Zero,
                0);

            if (colorBitmap == IntPtr.Zero || bits == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            Marshal.Copy(pixels, 0, bits, pixels.Length);

            var maskStride = ((size + 15) / 16) * 2;
            var maskBits = new byte[maskStride * size];

            for (var y = 0; y < size; y++)
            {
                var sourceRow = (size - 1 - y) * size;
                var maskRow = y * maskStride;

                for (var x = 0; x < size; x++)
                {
                    if (pixels[(sourceRow + x) * 4 + 3] == 0)
                    {
                        maskBits[maskRow + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                    }
                }
            }

            var maskHandle = GCHandle.Alloc(maskBits, GCHandleType.Pinned);
            try
            {
                maskBitmap = CreateBitmap(
                    size,
                    size,
                    1,
                    1,
                    maskHandle.AddrOfPinnedObject());
            }
            finally
            {
                maskHandle.Free();
            }

            if (maskBitmap == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            var iconInfo = new ICONINFO
            {
                fIcon = 1,
                hbmMask = maskBitmap,
                hbmColor = colorBitmap,
            };

            return CreateIconIndirect(ref iconInfo);
        }
        finally
        {
            if (maskBitmap != IntPtr.Zero)
            {
                _ = DeleteObject(maskBitmap);
            }

            if (colorBitmap != IntPtr.Zero)
            {
                _ = DeleteObject(colorBitmap);
            }

            _ = ReleaseDC(IntPtr.Zero, hdc);
        }
    }

    private static BITMAPINFOHEADER CreateBitmapInfoHeader(int size, bool bottomUp)
    {
        return new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = size,
            biHeight = bottomUp ? size : -size,
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BI_RGB,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public int fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetObjectW", SetLastError = true)]
    private static extern int GetObjectW(IntPtr h, int c, out BITMAP pv);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDIBits(
        IntPtr hdc,
        IntPtr hbm,
        uint start,
        uint cLines,
        byte[] lpvBits,
        ref BITMAPINFOHEADER lpbmi,
        uint usage);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(
        IntPtr hdc,
        ref BITMAPINFOHEADER pbmi,
        uint usage,
        out IntPtr ppvBits,
        IntPtr hSection,
        uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateBitmap(
        int nWidth,
        int nHeight,
        uint nPlanes,
        uint nBitCount,
        IntPtr lpvBits);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);
}
