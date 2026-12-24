using System.Diagnostics;
using ConsoleMode.Infrastructure;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class ProcessProbeTests
{
    [Fact]
    public void IsProcessRunning_DetectsCurrentProcessAndIgnoresMissingOne()
    {
        using var current = Process.GetCurrentProcess();

        Assert.True(ProcessProbe.IsProcessRunning(current.ProcessName));
        Assert.False(ProcessProbe.IsProcessRunning($"ConsoleModeMissingProcess{Guid.NewGuid():N}"));
    }
}
