using ConsoleMode.Models;

namespace ConsoleMode.Features.Display.Layout;

internal static class LayoutGeometry
{
    public static bool IsLayoutConnected(IReadOnlyList<LayoutMonitorItem> items)
    {
        if (items.Count <= 1)
        {
            return true;
        }

        var visited = new HashSet<LayoutMonitorItem> { items[0] };
        var queue = new Queue<LayoutMonitorItem>();
        queue.Enqueue(items[0]);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var candidate in items)
            {
                if (visited.Contains(candidate) || !Touches(current, candidate))
                {
                    continue;
                }

                visited.Add(candidate);
                queue.Enqueue(candidate);
            }
        }

        return visited.Count == items.Count;
    }

    public static bool Touches(LayoutMonitorItem left, LayoutMonitorItem right)
    {
        var leftRight = (long)left.X + Math.Max(1, left.Width);
        var rightRight = (long)right.X + Math.Max(1, right.Width);
        var leftBottom = (long)left.Y + Math.Max(1, left.Height);
        var rightBottom = (long)right.Y + Math.Max(1, right.Height);

        var horizontalTouch = leftRight == right.X || rightRight == left.X;
        var horizontalOverlap = Math.Min(leftBottom, rightBottom) - Math.Max(left.Y, right.Y);
        if (horizontalTouch && horizontalOverlap > 0)
        {
            return true;
        }

        var verticalTouch = leftBottom == right.Y || rightBottom == left.Y;
        var verticalOverlap = Math.Min(leftRight, rightRight) - Math.Max(left.X, right.X);
        return verticalTouch && verticalOverlap > 0;
    }

    public static bool HasOverlap(IReadOnlyList<LayoutMonitorItem> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                if (Overlaps(items[i], items[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool OverlapsAny(LayoutMonitorItem item, IReadOnlyList<LayoutMonitorItem> others) =>
        others.Any(other => Overlaps(item, other));

    public static bool Overlaps(LayoutMonitorItem left, LayoutMonitorItem right)
    {
        var leftRight = (long)left.X + Math.Max(1, left.Width);
        var rightRight = (long)right.X + Math.Max(1, right.Width);
        var leftBottom = (long)left.Y + Math.Max(1, left.Height);
        var rightBottom = (long)right.Y + Math.Max(1, right.Height);

        return left.X < rightRight &&
               right.X < leftRight &&
               left.Y < rightBottom &&
               right.Y < leftBottom;
    }

    public static void PlaceNewItem(LayoutMonitorItem item, IReadOnlyList<LayoutMonitorItem> items)
    {
        var others = items
            .Where(candidate => candidate.Enabled && !ReferenceEquals(candidate, item))
            .ToList();

        if (others.Count == 0)
        {
            item.X = 0;
            item.Y = 0;
            return;
        }

        if (!OverlapsAny(item, others))
        {
            return;
        }

        var primary = others.FirstOrDefault(candidate => candidate.Primary) ?? others[0];
        var right = others.Max(candidate => (long)candidate.X + candidate.Width);
        item.X = (int)right;
        item.Y = primary.Y;

        var guard = 0;
        while (OverlapsAny(item, others) && guard++ < 64)
        {
            item.Y += (int)Math.Max(1, item.Height);
        }
    }

    public static void EnsureNoOverlap(LayoutMonitorItem item, IReadOnlyList<LayoutMonitorItem> items)
    {
        var others = items
            .Where(candidate => candidate.Enabled && !ReferenceEquals(candidate, item))
            .ToList();

        if (others.Count > 0 && OverlapsAny(item, others))
        {
            PlaceNewItem(item, items);
        }
    }

    public static (int X, int Y) ResolveDragPosition(
        LayoutMonitorItem item,
        int rawX,
        int rawY,
        double scale,
        IReadOnlyList<LayoutMonitorItem> items)
    {
        var others = items
            .Where(candidate => candidate.Enabled && !ReferenceEquals(candidate, item))
            .ToList();

        if (others.Count == 0)
        {
            return (rawX, rawY);
        }

        var threshold = Math.Max(1, (int)Math.Round(16 / Math.Max(0.0001, scale)));
        var xSegments = others
            .Select(other => (Start: other.X, Size: (int)Math.Max(1, other.Width)))
            .ToList();
        var ySegments = others
            .Select(other => (Start: other.Y, Size: (int)Math.Max(1, other.Height)))
            .ToList();

        var snappedX = SnapAxis(rawX, item.Width, xSegments, threshold);
        var snappedY = SnapAxis(rawY, item.Height, ySegments, threshold);

        if (!OverlapsAt(item, snappedX, snappedY, others))
        {
            return (snappedX, snappedY);
        }

        var candidates = new List<(int X, int Y)>
        {
            (rawX, rawY),
            (snappedX, snappedY),
        };

        foreach (var other in others)
        {
            candidates.Add((other.X + (int)Math.Max(1, other.Width), snappedY));
            candidates.Add((other.X - (int)Math.Max(1, item.Width), snappedY));
            candidates.Add((snappedX, other.Y + (int)Math.Max(1, other.Height)));
            candidates.Add((snappedX, other.Y - (int)Math.Max(1, item.Height)));
        }

        var bestX = item.X;
        var bestY = item.Y;
        var bestDistance = double.MaxValue;

        foreach (var candidate in candidates)
        {
            if (OverlapsAt(item, candidate.X, candidate.Y, others))
            {
                continue;
            }

            var distance = Math.Pow(candidate.X - rawX, 2) + Math.Pow(candidate.Y - rawY, 2);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestX = candidate.X;
                bestY = candidate.Y;
            }
        }

        return (bestX, bestY);
    }

    public static int SnapAxis(
        int value,
        uint size,
        IReadOnlyList<(int Start, int Size)> others,
        int threshold)
    {
        var best = value;
        var bestDistance = threshold + 1;
        var itemSize = (int)Math.Max(1, size);

        foreach (var other in others)
        {
            Consider(other.Start);
            Consider(other.Start + other.Size);
            Consider(other.Start - itemSize);
            Consider(other.Start + other.Size - itemSize);
        }

        return best;

        void Consider(int candidate)
        {
            var distance = Math.Abs(candidate - value);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }
    }

    public static bool OverlapsAt(
        LayoutMonitorItem item,
        int x,
        int y,
        IReadOnlyList<LayoutMonitorItem> others)
    {
        var itemRight = (long)x + Math.Max(1, item.Width);
        var itemBottom = (long)y + Math.Max(1, item.Height);

        foreach (var other in others)
        {
            var otherRight = (long)other.X + Math.Max(1, other.Width);
            var otherBottom = (long)other.Y + Math.Max(1, other.Height);

            if (x < otherRight &&
                other.X < itemRight &&
                y < otherBottom &&
                other.Y < itemBottom)
            {
                return true;
            }
        }

        return false;
    }
}
