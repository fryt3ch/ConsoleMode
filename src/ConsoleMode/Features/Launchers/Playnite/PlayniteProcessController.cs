using System.Diagnostics;
using ConsoleMode.Infrastructure;

namespace ConsoleMode.Features.Launchers.Playnite;

internal sealed class PlayniteProcessController
{
    private static readonly string[] IgnoredProcessNames =
    [
        "steam",
        "steamwebhelper",
        "explorer",
        "cmd",
        "conhost",
        "powershell",
        "pwsh",
        "wscript",
        "cscript",
        "rundll32",
        "playnite",
        "playnite.fullscreenapp",
        "playnite.desktopapp",
    ];

    public bool IsPlayniteRunning() =>
        IsFullscreenProcessRunning() ||
        ProcessProbe.IsProcessRunning("Playnite.DesktopApp");

    private static bool IsFullscreenProcessRunning() =>
        ProcessProbe.IsProcessRunning("Playnite.FullscreenApp") ||
        ProcessProbe.IsProcessRunning("Playnite");

    public bool IsFullscreenWindowRunning()
    {
        foreach (var name in new[] { "Playnite.FullscreenApp", "Playnite" })
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(name);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to enumerate '{name}' processes: {ex.Message}");
                continue;
            }

            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (process.MainWindowHandle != IntPtr.Zero)
                        {
                            return true;
                        }
                    }
                    catch
                    {
                        // process exited or cannot be queried
                    }
                }
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }
        }

        return false;
    }

    public void ClosePlaynite(AppSettings settings)
    {
        var desktop = PlayniteLocator.GetDesktopExe(settings);
        if (desktop is not null && TryStart(desktop, "--shutdown", Path.GetDirectoryName(desktop)))
        {
            return;
        }

        var processes = new List<Process>();
        foreach (var name in new[] { "Playnite.FullscreenApp", "Playnite.DesktopApp", "Playnite" })
        {
            try
            {
                processes.AddRange(Process.GetProcessesByName(name));
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to enumerate '{name}' processes: {ex.Message}");
            }
        }

        if (processes.Count == 0)
        {
            return;
        }

        try
        {
            foreach (var process in processes)
            {
                try
                {
                    process.CloseMainWindow();
                }
                catch
                {
                    // ignore
                }
            }

            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline && processes.Any(process => !HasExited(process)))
            {
                Thread.Sleep(100);
            }

            foreach (var process in processes.Where(process => !HasExited(process)))
            {
                try
                {
                    process.Kill();
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"Failed to close Playnite process {process.Id}: {ex.Message}");
                }
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    public bool TryStart(string fileName, string? arguments, string? workingDirectory)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = true,
            };

            if (!string.IsNullOrWhiteSpace(arguments))
            {
                startInfo.Arguments = arguments;
            }

            if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            {
                startInfo.WorkingDirectory = workingDirectory;
            }

            Process.Start(startInfo);
            AppLogger.Info($"Started {Path.GetFileName(fileName)}{(string.IsNullOrWhiteSpace(arguments) ? string.Empty : " " + arguments)}");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to start '{fileName}'", ex);
            return false;
        }
    }

    public HashSet<string> GetRunningProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var processes = Process.GetProcesses();

        try
        {
            foreach (var process in processes)
            {
                try
                {
                    var name = process.ProcessName;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        names.Add(name);
                    }
                }
                catch
                {
                    // ignore processes that exited or cannot be accessed
                }
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }

        names.ExceptWith(IgnoredProcessNames);
        return names;
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch
        {
            return true;
        }
    }
}
