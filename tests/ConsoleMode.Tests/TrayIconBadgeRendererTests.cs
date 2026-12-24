using ConsoleMode.UI.Tray;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class TrayIconBadgeRendererTests
{
    private static byte[] Render(bool monitoringEnabled, int size = 64)
    {
        var pixels = new byte[size * size * 4];
        TrayIconBadgeRenderer.DrawBadge(size, pixels, monitoringEnabled);
        return pixels;
    }

    [Fact]
    public void DrawBadge_ActiveUsesGreenCenterAndLeavesOutsideTransparent()
    {
        var pixels = Render(monitoringEnabled: true);

        var offset = (47 * 64 + 47) * 4;
        Assert.Equal(255, pixels[offset + 3]);
        Assert.Equal(0x7A, pixels[offset]);
        Assert.Equal(0xD7, pixels[offset + 1]);
        Assert.Equal(0x6F, pixels[offset + 2]);

        Assert.Equal(0, pixels[0]);
        Assert.Equal(0, pixels[1]);
        Assert.Equal(0, pixels[2]);
        Assert.Equal(0, pixels[3]);
    }

    [Fact]
    public void DrawBadge_InactiveUsesRedCenter()
    {
        var pixels = Render(monitoringEnabled: false);

        var offset = (47 * 64 + 47) * 4;
        Assert.Equal(255, pixels[offset + 3]);
        Assert.Equal(0x80, pixels[offset]);
        Assert.Equal(0x8A, pixels[offset + 1]);
        Assert.Equal(0xFF, pixels[offset + 2]);
    }
}
