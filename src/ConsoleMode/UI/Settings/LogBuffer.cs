using System.Collections.Concurrent;

namespace ConsoleMode.UI.Settings;

internal sealed class LogBuffer
{
    public const int MaxLines = 2000;

    private readonly ConcurrentQueue<string> _queue = new();
    private readonly List<string> _lines = new();

    public IReadOnlyList<string> Lines => _lines;

    public void Seed(IEnumerable<string> lines)
    {
        while (_queue.TryDequeue(out _))
        {
        }

        _lines.Clear();
        _lines.AddRange(lines);
    }

    public void Enqueue(string line) => _queue.Enqueue(line);

    public bool Flush()
    {
        var added = false;
        while (_queue.TryDequeue(out var line))
        {
            _lines.Add(line);
            added = true;
        }

        if (!added)
        {
            return false;
        }

        if (_lines.Count > MaxLines)
        {
            _lines.RemoveRange(0, _lines.Count - MaxLines);
        }

        return true;
    }

    public void DrainQueue()
    {
        while (_queue.TryDequeue(out _))
        {
        }
    }
}
