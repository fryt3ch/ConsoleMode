using ConsoleMode.Features.Display.Layout;
using ConsoleMode.Models;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class LayoutGeometryTests
{
    private static LayoutMonitorItem Item(
        uint width,
        uint height,
        int x = 0,
        int y = 0,
        bool enabled = true,
        bool primary = false) => new()
    {
        Monitor = new DisplayMonitorModel(),
        Width = width,
        Height = height,
        X = x,
        Y = y,
        Enabled = enabled,
        Primary = primary,
    };

    [Fact]
    public void IsLayoutConnected_EmptyAndSingleAreConnected()
    {
        Assert.True(LayoutGeometry.IsLayoutConnected(Array.Empty<LayoutMonitorItem>()));
        Assert.True(LayoutGeometry.IsLayoutConnected([Item(1920, 1080)]));
    }

    [Fact]
    public void IsLayoutConnected_TrueWhenEdgesTouch()
    {
        var items = new[]
        {
            Item(1920, 1080, 0, 0),
            Item(1920, 1080, 1920, 0),
            Item(1920, 1080, 1920, 1080),
        };

        Assert.True(LayoutGeometry.IsLayoutConnected(items));
    }

    [Fact]
    public void IsLayoutConnected_FalseWhenGapOrOnlyOverlap()
    {
        var gap = new[]
        {
            Item(1920, 1080, 0, 0),
            Item(1920, 1080, 1930, 0),
        };
        var overlappingWithoutEdgeTouch = new[]
        {
            Item(1920, 1080, 0, 0),
            Item(1920, 1080, 1000, 100),
        };

        Assert.False(LayoutGeometry.IsLayoutConnected(gap));
        Assert.False(LayoutGeometry.IsLayoutConnected(overlappingWithoutEdgeTouch));
    }

    [Fact]
    public void HasOverlap_DetectsOverlapButAllowsTouchingEdges()
    {
        var touching = new[]
        {
            Item(1920, 1080, 0, 0),
            Item(1920, 1080, 1920, 0),
        };
        var overlapping = new[]
        {
            Item(1920, 1080, 0, 0),
            Item(1920, 1080, 1919, 0),
        };

        Assert.False(LayoutGeometry.HasOverlap(touching));
        Assert.True(LayoutGeometry.HasOverlap(overlapping));
    }

    [Fact]
    public void SnapAxis_SnapsOnlyWithinThreshold()
    {
        var others = new (int Start, int Size)[] { (0, 1920) };

        Assert.Equal(1920, LayoutGeometry.SnapAxis(1912, 1920, others, 16));
        Assert.Equal(1900, LayoutGeometry.SnapAxis(1900, 1920, others, 16));
    }

    [Fact]
    public void ResolveDragPosition_ReturnsRawPositionWithoutOtherMonitors()
    {
        var item = Item(1920, 1080, 10, 10);

        var result = LayoutGeometry.ResolveDragPosition(item, 123, 456, 1, [item]);

        Assert.Equal((123, 456), result);
    }

    [Fact]
    public void ResolveDragPosition_SnapsToNeighborEdge()
    {
        var item = Item(1920, 1080, 2500, 1000);
        var other = Item(1920, 1080, 0, 0, primary: true);

        var result = LayoutGeometry.ResolveDragPosition(item, 1925, 1000, 1, [item, other]);

        Assert.Equal((1920, 1000), result);
    }

    [Fact]
    public void ResolveDragPosition_AvoidsOverlapByChoosingNearestFreeCandidate()
    {
        var item = Item(1920, 1080);
        var other = Item(1920, 1080, 0, 0, primary: true);

        var result = LayoutGeometry.ResolveDragPosition(item, 100, 100, 1, [item, other]);

        Assert.Equal((100, 1080), result);
        Assert.False(LayoutGeometry.OverlapsAt(item, result.X, result.Y, [other]));
    }

    [Fact]
    public void PlaceNewItem_UsesOriginWithoutOthers_AndPlacesToTheRightOtherwise()
    {
        var alone = Item(1920, 1080, 500, 500);
        LayoutGeometry.PlaceNewItem(alone, [alone]);
        Assert.Equal(0, alone.X);
        Assert.Equal(0, alone.Y);

        var other = Item(1920, 1080, 0, 40, primary: true);
        var item = Item(1920, 1080, 0, 0);
        LayoutGeometry.PlaceNewItem(item, [other, item]);

        Assert.Equal(1920, item.X);
        Assert.Equal(40, item.Y);
    }

    [Fact]
    public void EnsureNoOverlap_MovesOverlappingItem()
    {
        var other = Item(1920, 1080, 0, 0, primary: true);
        var item = Item(1920, 1080, 0, 0);

        LayoutGeometry.EnsureNoOverlap(item, [other, item]);

        Assert.False(LayoutGeometry.Overlaps(item, other));
        Assert.Equal(1920, item.X);
    }
}
