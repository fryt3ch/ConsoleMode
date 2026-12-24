using System.Diagnostics;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

namespace ConsoleMode.Services;

internal static class SetupService
{
    private const string ProcessName = "ConsoleMode";
    private const string LegacyProcessName = "ConsoleModeSwitcher";
    private const string DisplayName = "Console Mode";
    private const string Publisher = "frytech";
    private const string ExeFileName = "ConsoleMode.exe";
    private const string ShortcutFileName = "Console Mode.lnk";
    private const string UninstallRegistryPath =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\frytech.ConsoleMode";

    private static readonly string SetupLogPath =
        Path.Combine(Path.GetTempPath(), "ConsoleMode-setup.log");

    public static int Install()
    {
        try
        {
            var installDir = NormalizePath(AppPaths.InstallDir);
            var sourceDir = NormalizePath(AppContext.BaseDirectory);
            var currentPid = Environment.ProcessId;

            if (!string.Equals(sourceDir, installDir, StringComparison.OrdinalIgnoreCase))
            {
                TerminateRunningProcesses(currentPid);
                ReplaceInstallDirectory(sourceDir, installDir);
            }

            var exePath = Path.Combine(installDir, ExeFileName);
            if (!File.Exists(exePath))
            {
                throw new FileNotFoundException("Installed executable was not found.", exePath);
            }

            WriteUninstallEntry(installDir, exePath);
            TryCreateStartMenuShortcut(exePath, installDir);
            Log($"Install completed into '{installDir}'.");
            return 0;
        }
        catch (Exception ex)
        {
            Log($"Install failed: {ex}");
            return 1;
        }
    }

    public static int Uninstall()
    {
        try
        {
            TerminateRunningProcesses(Environment.ProcessId);
            TryDeleteUninstallEntry();
            TryDeleteStartMenuShortcut();
            ScheduleInstallDirectoryCleanup(AppPaths.InstallDir);
            Log("Uninstall scheduled.");
            return 0;
        }
        catch (Exception ex)
        {
            Log($"Uninstall failed: {ex}");
            return 1;
        }
    }

    private static void TerminateRunningProcesses(int currentPid)
    {
        foreach (var processName in new[] { ProcessName, LegacyProcessName })
        {
            foreach (var process in Process.GetProcessesByName(processName))
            {
                try
                {
                    if (process.Id == currentPid)
                    {
                        continue;
                    }

                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(5000);
                    }
                }
                catch (Exception ex)
                {
                    Log($"Failed to terminate process '{processName}' ({process.Id}): {ex.Message}");
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
    }

    private static void ReplaceInstallDirectory(string sourceDir, string installDir)
    {
        if (Directory.Exists(installDir))
        {
            Directory.Delete(installDir, recursive: true);
        }

        Directory.CreateDirectory(installDir);

        foreach (var sourceSubDir in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDir, sourceSubDir);
            Directory.CreateDirectory(Path.Combine(installDir, relative));
        }

        foreach (var sourceFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDir, sourceFile);
            var target = Path.Combine(installDir, relative);
            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Copy(sourceFile, target, overwrite: true);
        }
    }

    private static void WriteUninstallEntry(string installDir, string exePath)
    {
        var assemblyVersion = Assembly.GetExecutingAssembly().GetName().Version;
        var version = assemblyVersion is null
            ? "2.1.0"
            : $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{Math.Max(0, assemblyVersion.Build)}";

        using var key = Registry.CurrentUser.CreateSubKey(UninstallRegistryPath, writable: true)
            ?? throw new InvalidOperationException("Unable to create the uninstall registry key.");

        key.SetValue("DisplayName", DisplayName, RegistryValueKind.String);
        key.SetValue("Publisher", Publisher, RegistryValueKind.String);
        key.SetValue("DisplayVersion", version, RegistryValueKind.String);
        key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
        key.SetValue("DisplayIcon", $"\"{exePath}\",0", RegistryValueKind.String);
        key.SetValue("UninstallString", $"\"{exePath}\" --uninstall", RegistryValueKind.String);
        key.SetValue("QuietUninstallString", $"\"{exePath}\" --uninstall", RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
    }

    private static void TryDeleteUninstallEntry()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistryPath, throwOnMissingSubKey: false);
        }
        catch (Exception ex)
        {
            Log($"Failed to delete the uninstall registry key: {ex.Message}");
        }
    }

    private static void TryCreateStartMenuShortcut(string exePath, string installDir)
    {
        try
        {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            Directory.CreateDirectory(programs);
            var shortcutPath = Path.Combine(programs, ShortcutFileName);

            const string script = """
                $shell = New-Object -ComObject WScript.Shell
                $shortcut = $shell.CreateShortcut($env:CONSOLE_MODE_SHORTCUT)
                $shortcut.TargetPath = $env:CONSOLE_MODE_TARGET
                $shortcut.WorkingDirectory = $env:CONSOLE_MODE_WORKDIR
                $shortcut.Description = $env:CONSOLE_MODE_DESCRIPTION
                $shortcut.IconLocation = "$($env:CONSOLE_MODE_TARGET),0"
                $shortcut.Save()
                """;

            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-Command");
            startInfo.ArgumentList.Add(script);
            startInfo.Environment["CONSOLE_MODE_SHORTCUT"] = shortcutPath;
            startInfo.Environment["CONSOLE_MODE_TARGET"] = exePath;
            startInfo.Environment["CONSOLE_MODE_WORKDIR"] = installDir;
            startInfo.Environment["CONSOLE_MODE_DESCRIPTION"] = DisplayName;

            using var process = Process.Start(startInfo);
            if (process is null || !process.WaitForExit(15000) || process.ExitCode != 0)
            {
                Log("Failed to create the Start Menu shortcut via PowerShell.");
            }
        }
        catch (Exception ex)
        {
            Log($"Failed to create the Start Menu shortcut: {ex.Message}");
        }
    }

    private static void TryDeleteStartMenuShortcut()
    {
        try
        {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            var shortcutPath = Path.Combine(programs, ShortcutFileName);
            if (File.Exists(shortcutPath))
            {
                File.Delete(shortcutPath);
            }
        }
        catch (Exception ex)
        {
            Log($"Failed to delete the Start Menu shortcut: {ex.Message}");
        }
    }

    private static void ScheduleInstallDirectoryCleanup(string installDir)
    {
        var target = NormalizePath(installDir);
        var commandPath = Path.Combine(
            Path.GetTempPath(),
            $"ConsoleMode-uninstall-{Guid.NewGuid():N}.cmd");

        var content = string.Join(
            "\r\n",
            "@echo off",
            "setlocal",
            $"taskkill /F /IM {ExeFileName} >nul 2>&1",
            "ping -n 2 127.0.0.1 >nul",
            "rmdir /s /q \"%CONSOLE_MODE_TARGET%\" >nul 2>&1",
            "del /f /q \"%~f0\" >nul 2>&1");

        File.WriteAllText(commandPath, content, Encoding.ASCII);

        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /s /c \"\"{commandPath}\"\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetTempPath(),
        };
        startInfo.Environment["CONSOLE_MODE_TARGET"] = target;

        Process.Start(startInfo);
    }

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(
                SetupLogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Setup logging must never fail installation.
        }
    }
}
