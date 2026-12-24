using System.Runtime.InteropServices;

namespace ConsoleModeSwitcher.Tray;

internal static class TrayIconRenderer
{
    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;

    private const byte OutlineR = 0x18;
    private const byte OutlineG = 0x18;
    private const byte OutlineB = 0x18;
    private const float OutlineAlpha = 0.85f;

    private static readonly (byte R, byte G, byte B) ActiveColor = (0x6F, 0xD7, 0x7A);
    private static readonly (byte R, byte G, byte B) InactiveColor = (0xFF, 0x8A, 0x80);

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

            DrawBadge(width, pixels, monitoringEnabled);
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

    private static void DrawBadge(int size, byte[] pixels, bool monitoringEnabled)
    {
        var pixelSize = (float)size;
        var radius = pixelSize * 0.235f;
        var margin = pixelSize * 0.03f;
        var centerX = pixelSize - margin - radius;
        var centerY = pixelSize - margin - radius;
        var outlineWidth = Math.Max(1f, pixelSize * 0.07f);
        var innerRadius = Math.Max(0f, radius - outlineWidth);
        var color = monitoringEnabled ? ActiveColor : InactiveColor;

        var minX = Math.Max(0, (int)MathF.Floor(centerX - radius - 1f));
        var maxX = Math.Min(size - 1, (int)MathF.Ceiling(centerX + radius + 1f));
        var minY = Math.Max(0, (int)MathF.Floor(centerY - radius - 1f));
        var maxY = Math.Min(size - 1, (int)MathF.Ceiling(centerY + radius + 1f));

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x + 0.5f - centerX;
                var dy = y + 0.5f - centerY;
                var distance = MathF.Sqrt(dx * dx + dy * dy);
                var offset = (y * size + x) * 4;

                var outlineCoverage = CircleCoverage(radius, distance);
                if (outlineCoverage > 0f)
                {
                    BlendOver(pixels, offset, OutlineR, OutlineG, OutlineB, OutlineAlpha * outlineCoverage);
                }

                var fillCoverage = CircleCoverage(innerRadius, distance);
                if (fillCoverage > 0f)
                {
                    BlendOver(pixels, offset, color.R, color.G, color.B, fillCoverage);
                }
            }
        }
    }

    private static float CircleCoverage(float radius, float distance)
    {
        return Math.Clamp(radius - distance + 0.5f, 0f, 1f);
    }

    private static void BlendOver(byte[] pixels, int offset, byte r, byte g, byte b, float alpha)
    {
        var sourceAlpha = Math.Clamp(alpha, 0f, 1f);
        if (sourceAlpha <= 0f)
        {
            return;
        }

        var destinationAlpha = pixels[offset + 3] / 255f;
        var remaining = 1f - sourceAlpha;
        var outputAlpha = sourceAlpha + destinationAlpha * remaining;

        if (outputAlpha <= 0f)
        {
            pixels[offset] = 0;
            pixels[offset + 1] = 0;
            pixels[offset + 2] = 0;
            pixels[offset + 3] = 0;
            return;
        }

        var destinationWeight = destinationAlpha * remaining;

        pixels[offset] = ToByte((b * sourceAlpha + pixels[offset] * destinationWeight) / outputAlpha);
        pixels[offset + 1] = ToByte((g * sourceAlpha + pixels[offset + 1] * destinationWeight) / outputAlpha);
        pixels[offset + 2] = ToByte((r * sourceAlpha + pixels[offset + 2] * destinationWeight) / outputAlpha);
        pixels[offset + 3] = ToByte(outputAlpha * 255f);
    }

    private static byte ToByte(float value)
    {
        return (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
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
