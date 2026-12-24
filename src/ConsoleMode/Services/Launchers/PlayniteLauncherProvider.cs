using System.Diagnostics;
using ConsoleMode.Infrastructure;

namespace ConsoleMode.Services;

public sealed class PlayniteLauncherProvider : ILauncherProvider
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

    public string Id => LauncherIds.Playnite;
    public string DisplayName => "Playnite";

    public bool RequiresFrontend(AppSettings settings) => settings.RequirePlaynite;

    public bool IsRunning(AppSettings settings) => IsPlayniteRunning();

    public bool IsConsoleFrontendRunning(AppSettings settings) => IsFullscreenWindowRunning();

    public TimeSpan FrontendStartupGrace => TimeSpan.FromSeconds(20);

    public TimeSpan FrontendCloseGrace => TimeSpan.FromSeconds(3);

    public void EnterConsoleMode(AppSettings settings)
    {
        var exe = PlayniteLocator.GetFullscreenExe(settings);
        if (exe is null)
        {
            AppLogger.Warn("Playnite installation not found - set the Playnite path in settings.");
            return;
        }

        TryStart(exe, null, Path.GetDirectoryName(exe));
    }

    public void ExitConsoleMode(AppSettings settings)
    {
        var behavior = PlayniteExitModes.Normalize(settings.PlayniteExitBehavior);

        if (string.Equals(behavior, PlayniteExitModes.Leave, StringComparison.Ordinal))
        {
            return;
        }

        if (!IsPlayniteRunning())
        {
            AppLogger.Info("Playnite is not running - skipping exit action.");
            return;
        }

        if (string.Equals(behavior, PlayniteExitModes.Desktop, StringComparison.Ordinal))
        {
            var desktop = PlayniteLocator.GetDesktopExe(settings);
            if (desktop is null)
            {
                AppLogger.Warn("Playnite Desktop executable not found - cannot switch to Desktop Mode.");
                return;
            }

            AppLogger.Info("Switching Playnite to Desktop Mode...");
            TryStart(desktop, null, Path.GetDirectoryName(desktop));
            return;
        }

        AppLogger.Info("Closing Playnite...");
        ClosePlaynite(settings);
    }

    public void CancelPending()
    {
    }

    public LauncherScanResult ScanGames(AppSettings settings)
    {
        var result = PlayniteGameScanner.ScanLibrary(settings);
        var games = result.Games
            .Select(game => new LauncherGame(game.RuleKey, game.Name, "Playnite"))
            .ToArray();

        return new LauncherScanResult(games, result.Status, result.UpdatedUtc);
    }

    public string? GetRunningGameKey(AppSettings settings)
    {
        PlayniteGameScanner.RequestBackgroundRefresh(settings);

        var lookup = PlayniteGameScanner.GetCachedLookup();
        if (lookup is null || lookup.Count == 0)
        {
            return null;
        }

        var games = lookup.Values;

        var steamAppId = SteamGameScanner.GetRunningAppId();
        if (steamAppId > 0)
        {
            foreach (var game in games)
            {
                if (game.SteamAppId == steamAppId)
                {
                    return game.RuleKey;
                }
            }
        }

        if (!games.Any(game => game.ProcessNames.Count > 0))
        {
            return null;
        }

        var running = GetRunningProcessNames();
        if (running.Count == 0)
        {
            return null;
        }

        foreach (var game in games)
        {
            foreach (var processName in game.ProcessNames)
            {
                if (running.Contains(processName))
                {
                    return game.RuleKey;
                }
            }
        }

        return null;
    }

    public bool TryGetGameName(string key, AppSettings settings, out string name)
    {
        name = string.Empty;

        if (!key.StartsWith("playnite:", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(key["playnite:".Length..], out var id))
        {
            return false;
        }

        if (!PlayniteGameScanner.TryGetCachedGame(id, out var game))
        {
            return false;
        }

        name = game.Name;
        return true;
    }

    private static bool IsPlayniteRunning() =>
        IsFullscreenProcessRunning() ||
        ProcessProbe.IsProcessRunning("Playnite.DesktopApp");

    private static bool IsFullscreenProcessRunning() =>
        ProcessProbe.IsProcessRunning("Playnite.FullscreenApp") ||
        ProcessProbe.IsProcessRunning("Playnite");

    private static bool IsFullscreenWindowRunning()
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

    private static void ClosePlaynite(AppSettings settings)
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

    private static bool TryStart(string fileName, string? arguments, string? workingDirectory)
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

    private static HashSet<string> GetRunningProcessNames()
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
}
