namespace ConsoleMode.UI.Tray;

internal static class TrayIconBadgeRenderer
{
    private const byte OutlineR = 0x18;
    private const byte OutlineG = 0x18;
    private const byte OutlineB = 0x18;
    private const float OutlineAlpha = 0.85f;

    private static readonly (byte R, byte G, byte B) ActiveColor = (0x6F, 0xD7, 0x7A);
    private static readonly (byte R, byte G, byte B) InactiveColor = (0xFF, 0x8A, 0x80);

    public static void DrawBadge(int size, byte[] pixels, bool monitoringEnabled)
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
}
