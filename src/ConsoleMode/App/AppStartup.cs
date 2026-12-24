using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Localization;
using ConsoleMode.UI;

namespace ConsoleMode.Hosting;

internal static class AppStartup
{
    public static (AppSettings Settings, AppServices Services) Initialize()
    {
        AppPaths.MigrateLegacyIfNeeded();
        AppPaths.EnsureCreated();
        if (AppPaths.MigratedLegacy)
        {
            AppLogger.Info($"Migrated application data from '{AppPaths.LegacyRoot}' to '{AppPaths.Root}'.");
        }

        if (!string.IsNullOrWhiteSpace(AppPaths.MigrationError))
        {
            AppLogger.Warn($"Failed to migrate some application data from '{AppPaths.LegacyRoot}': {AppPaths.MigrationError}");
        }

        var settings = SettingsStore.Load();
        AutostartService.MigrateLegacy();
        AutostartService.EnsureHiddenArgument();
        Localizer.Instance.SetLanguage(settings.Language);
        ThemeService.Apply(settings.Theme);
        AppLogger.Info($"UI language: {Localizer.Instance.Language}, theme: {settings.Theme}.");

        var audio = new AudioSessionService();
        var profiles = new ProfileStore(audio: audio);

        var steamScanner = new SteamGameScanner();
        var playniteScanner = new PlayniteGameScanner();
        var launchers = new LauncherRegistry(steamScanner, playniteScanner);
        var steamIntro = new SteamIntroService(steamScanner);

        var startupSettings = settings.Clone();
        _ = Task.Run(() => steamIntro.ApplyStartupState(startupSettings.DisableBigPictureIntro));

        profiles.MigrateLegacyProfiles();

        var settingsChanged = profiles.EnsureDesktopProfile(settings);
        if (profiles.NormalizeSettingsReferences(settings))
        {
            settingsChanged = true;
        }

        if (settingsChanged)
        {
            SettingsStore.Save(settings);
        }

        profiles.LockDesktopProfile();

        var willEnterConsole =
            settings.MonitoringEnabled &&
            settings.AutoSwitch &&
            profiles.Exists(settings.ConsoleMode) &&
            XInput.IsControllerConnected();
        if (settings.ApplyDesktopOnStart && !willEnterConsole)
        {
            _ = Task.Run(() =>
            {
                if (profiles.ApplyDesktopIfNeeded(out var error))
                {
                    AppLogger.Info("Applied Desktop profile on startup.");
                }
                else if (!string.IsNullOrWhiteSpace(error) &&
                         !string.Equals(error, "ProfileNotFound", StringComparison.Ordinal))
                {
                    AppLogger.Warn($"Failed to apply Desktop profile on startup: {error}");
                }
            });
        }

        return (
            settings,
            new AppServices
            {
                Audio = audio,
                Profiles = profiles,
                Launchers = launchers,
                SteamIntro = steamIntro,
            });
    }
}
