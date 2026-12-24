using Microsoft.Win32;

namespace ConsoleMode.Infrastructure;

public static class AutostartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ConsoleMode";
    private const string LegacyValueName = "ConsoleModeSwitcher";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return true;
            }

            var legacyValue = key?.GetValue(LegacyValueName) as string;
            return !string.IsNullOrWhiteSpace(legacyValue);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to read autostart state", ex);
            return false;
        }
    }

    public static void MigrateLegacy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return;
            }

            var legacyValue = key.GetValue(LegacyValueName) as string;
            if (string.IsNullOrWhiteSpace(legacyValue))
            {
                return;
            }

            var value = key.GetValue(ValueName) as string;
            if (string.IsNullOrWhiteSpace(value))
            {
                var command = BuildCommandLine();
                key.SetValue(ValueName, command, RegistryValueKind.String);
                AppLogger.Info($"Autostart migrated: {command}");
            }

            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to migrate autostart settings", ex);
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                throw new InvalidOperationException("Unable to open HKCU Run key.");
            }

            if (enabled)
            {
                var command = BuildCommandLine();
                key.SetValue(ValueName, command, RegistryValueKind.String);
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
                AppLogger.Info($"Autostart enabled: {command}");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
                AppLogger.Info("Autostart disabled");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to set autostart to {enabled}", ex);
            throw;
        }
    }

    public static void EnsureHiddenArgument()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            var value = key?.GetValue(ValueName) as string;
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var command = BuildCommandLine();
            if (string.Equals(value, command, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            key!.SetValue(ValueName, command, RegistryValueKind.String);
            AppLogger.Info($"Autostart command updated: {command}");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to update autostart command", ex);
        }
    }

    private static string BuildCommandLine()
    {
        var exe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        return $"\"{exe}\" --hidden";
    }
}
