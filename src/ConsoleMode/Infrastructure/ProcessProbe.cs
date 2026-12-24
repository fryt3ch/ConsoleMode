using System.Diagnostics;

namespace ConsoleMode.Infrastructure;

public static class ProcessProbe
{
    public static bool IsProcessRunning(string processName)
    {
        var processes = GetProcesses(processName);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            Dispose(processes);
        }
    }

    public static bool IsSteamRunning() => IsProcessRunning("steam");

    public static bool IsSteamBigPictureRunning()
    {
        var processes = GetProcesses("steamwebhelper");
        try
        {
            return processes.Any(process =>
            {
                try
                {
                    return process.MainWindowTitle.Contains("Big Picture", StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            });
        }
        finally
        {
            Dispose(processes);
        }
    }

    private static Process[] GetProcesses(string name)
    {
        try
        {
            return Process.GetProcessesByName(name);
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to enumerate process '{name}'", ex);
            return Array.Empty<Process>();
        }
    }

    private static void Dispose(IEnumerable<Process> processes)
    {
        foreach (var process in processes)
        {
            process.Dispose();
        }
    }
}
