using ConsoleMode.UI.Settings;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class LogBufferTests
{
    [Fact]
    public void EnqueueAndFlush_AppendsLines()
    {
        var buffer = new LogBuffer();

        Assert.False(buffer.Flush());

        buffer.Enqueue("one");
        buffer.Enqueue("two");

        Assert.True(buffer.Flush());
        Assert.Equal(["one", "two"], buffer.Lines);
        Assert.False(buffer.Flush());
    }

    [Fact]
    public void Flush_TrimsOldestLinesOverCap()
    {
        var buffer = new LogBuffer();
        for (var i = 0; i < LogBuffer.MaxLines + 5; i++)
        {
            buffer.Enqueue(i.ToString());
        }

        Assert.True(buffer.Flush());
        Assert.Equal(LogBuffer.MaxLines, buffer.Lines.Count);
        Assert.Equal("5", buffer.Lines[0]);
        Assert.Equal((LogBuffer.MaxLines + 4).ToString(), buffer.Lines[^1]);
    }

    [Fact]
    public void Seed_ReplacesLinesAndDrainsQueuedEntries()
    {
        var buffer = new LogBuffer();
        buffer.Enqueue("pending");
        buffer.Seed(["seed-1", "seed-2"]);

        Assert.Equal(["seed-1", "seed-2"], buffer.Lines);
        Assert.False(buffer.Flush());
    }

    [Fact]
    public void DrainQueue_DiscardsQueuedEntriesOnly()
    {
        var buffer = new LogBuffer();
        buffer.Enqueue("kept-out");
        buffer.Seed(["existing"]);
        buffer.Enqueue("queued");
        buffer.DrainQueue();

        Assert.False(buffer.Flush());
        Assert.Equal(["existing"], buffer.Lines);
    }
}
