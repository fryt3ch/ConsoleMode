using ConsoleMode.Infrastructure;

namespace ConsoleMode.Features.Launchers.Steam;

public sealed class SteamIntroService
{
    private const string IntroResourceName = "ConsoleMode.Assets.bigpicture_startup_blank.webm";
    private const string IntroFileName = "bigpicture_startup.webm";

    private readonly SteamGameScanner _scanner;
    private readonly string _stateDirectory = Path.Combine(AppPaths.Root, "steam-intro");
    private readonly string _backupPath;
    private readonly string _legacyMarkerPath;

    public SteamIntroService(SteamGameScanner scanner)
    {
        _scanner = scanner;
        _backupPath = Path.Combine(_stateDirectory, "original.webm");
        _legacyMarkerPath = Path.Combine(_stateDirectory, "active.marker");
    }

    public bool TrySetEnabled(bool enabled, out string? errorKey)
    {
        errorKey = null;

        try
        {
            RemoveLegacyMarker();

            var targetPath = GetTargetPath();
            if (targetPath is null)
            {
                if (!enabled && !File.Exists(_backupPath))
                {
                    return true;
                }

                errorKey = "SteamNotFound";
                return false;
            }

            return enabled
                ? TryEnable(targetPath, out errorKey)
                : TryDisable(targetPath, out errorKey);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to change the Steam Big Picture intro state", ex);
            errorKey = enabled ? "SteamIntroEnableFailed" : "SteamIntroRestoreFailed";
            return false;
        }
    }

    

    public void ApplyStartupState(bool enabled)
    {
        try
        {
            if (!TrySetEnabled(enabled, out var errorKey) && !string.IsNullOrWhiteSpace(errorKey))
            {
                AppLogger.Warn($"Failed to apply the Steam intro setting on startup: {errorKey}.");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to apply the Steam intro startup state", ex);
        }
    }

    private bool TryEnable(string targetPath, out string? errorKey)
    {
        errorKey = null;

        try
        {
            var blankIntro = ReadBlankIntro();
            if (blankIntro.Length == 0)
            {
                errorKey = "SteamIntroEnableFailed";
                return false;
            }

            if (File.Exists(targetPath) && !FilesEqual(targetPath, blankIntro))
            {
                Directory.CreateDirectory(_stateDirectory);
                File.Copy(targetPath, _backupPath, overwrite: true);
            }

            var directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            WriteIntro(targetPath, blankIntro);
            AppLogger.Info($"Steam Big Picture intro replaced at '{targetPath}'.");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to enable the blank Steam Big Picture intro", ex);
            errorKey = "SteamIntroEnableFailed";
            return false;
        }
    }

    private bool TryDisable(string targetPath, out string? errorKey)
    {
        errorKey = null;

        try
        {
            var blankIntro = ReadBlankIntro();
            if (blankIntro.Length == 0)
            {
                errorKey = "SteamIntroRestoreFailed";
                return false;
            }

            if (File.Exists(_backupPath))
            {
                if (File.Exists(targetPath) && !FilesEqual(targetPath, blankIntro))
                {
                    File.Delete(_backupPath);
                    AppLogger.Info("Steam Big Picture intro was changed externally; keeping it.");
                    return true;
                }

                var directory = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var tempPath = targetPath + ".tmp";
                File.Copy(_backupPath, tempPath, overwrite: true);
                File.Move(tempPath, targetPath, overwrite: true);
                File.Delete(_backupPath);

                AppLogger.Info("Original Steam Big Picture intro restored.");
                return true;
            }

            if (File.Exists(targetPath) && FilesEqual(targetPath, blankIntro))
            {
                File.Delete(targetPath);
                AppLogger.Info("Blank Steam Big Picture intro removed.");
                return true;
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to restore the original Steam Big Picture intro", ex);
            errorKey = "SteamIntroRestoreFailed";
            return false;
        }
    }

    private string? GetTargetPath()
    {
        var steamPath = _scanner.GetSteamPath();
        if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
        {
            return null;
        }

        return Path.Combine(
            steamPath,
            "config",
            "uioverrides",
            "movies",
            IntroFileName);
    }

    private void RemoveLegacyMarker()
    {
        try
        {
            if (File.Exists(_legacyMarkerPath))
            {
                File.Delete(_legacyMarkerPath);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Failed to remove the legacy Steam intro marker: {ex.Message}");
        }
    }

    private static void WriteIntro(string targetPath, byte[] content)
    {
        var tempPath = targetPath + ".tmp";
        File.WriteAllBytes(tempPath, content);
        File.Move(tempPath, targetPath, overwrite: true);
    }

    private static byte[] ReadBlankIntro()
    {
        using var stream = typeof(SteamIntroService).Assembly.GetManifestResourceStream(IntroResourceName);
        if (stream is null)
        {
            return Array.Empty<byte>();
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static bool FilesEqual(string path, byte[] expected)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length != expected.Length)
            {
                return false;
            }

            return File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);
        }
        catch
        {
            return false;
        }
    }
}
