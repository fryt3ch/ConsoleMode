using System.Text;
using ConsoleMode.Features.Display.Native;
using ConsoleMode.Localization;

namespace ConsoleMode.Features.Display.Profiles;

internal sealed class ProfileSummaryFormatter
{
    private readonly object _cacheGate = new();
    private readonly Dictionary<string, (DateTime MtimeUtc, string Summary)> _summaryCache =
        new(StringComparer.OrdinalIgnoreCase);

    private string? _summaryLanguage;

    public void EnsureLanguage()
    {
        var language = Localizer.Instance.Language;

        lock (_cacheGate)
        {
            if (_summaryLanguage == language)
            {
                return;
            }

            _summaryCache.Clear();
            _summaryLanguage = language;
        }
    }

    public void Invalidate()
    {
        lock (_cacheGate)
        {
            _summaryCache.Clear();
            _summaryLanguage = null;
        }
    }

    public string GetCachedSummary(string file)
    {
        try
        {
            var mtime = File.GetLastWriteTimeUtc(file);

            lock (_cacheGate)
            {
                if (_summaryCache.TryGetValue(file, out var cached) && cached.MtimeUtc == mtime)
                {
                    return cached.Summary;
                }
            }

            string summary;
            if (ProfileFileRepository.TryReadMonitorFile(file, out var monitorProfile, out _) &&
                monitorProfile is { Monitors.Count: > 0 })
            {
                summary = FormatMonitorSummary(monitorProfile);
            }
            else if (ProfileFileRepository.TryReadFile(file, out var profile, out _) && profile is not null)
            {
                summary = FormatSummary(profile);
            }
            else
            {
                summary = Localizer.Get("ProfileTooltipReadError");
            }

            lock (_cacheGate)
            {
                _summaryCache[file] = (mtime, summary);
            }

            return summary;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to read display profile summary '{file}'", ex);
            return Localizer.Get("ProfileTooltipReadError");
        }
    }

    private static string FormatSummary(DisplayProfileFile profile)
    {
        var builder = new StringBuilder();
        builder.AppendLine(Localizer.Format("ProfileTooltipDisplays", profile.Paths.Count));

        if (profile.Paths.Count == 0)
        {
            builder.AppendLine(Localizer.Get("ProfileTooltipNoDisplays"));
            return builder.ToString().TrimEnd();
        }

        for (var i = 0; i < profile.Paths.Count; i++)
        {
            var path = profile.Paths[i];
            var sourceMode = LegacyDisplayProfileLookup.FindMode(
                profile,
                path.SourceModeIndex,
                path.SourceId,
                DisplayConfigNative.ModeInfoTypeSource);
            var targetMode = LegacyDisplayProfileLookup.FindMode(
                profile,
                path.TargetModeIndex,
                path.TargetId,
                DisplayConfigNative.ModeInfoTypeTarget);
            var monitor = targetMode?.Monitor;

            var displayName = !string.IsNullOrWhiteSpace(monitor?.FriendlyName)
                ? monitor!.FriendlyName
                : !string.IsNullOrWhiteSpace(monitor?.DevicePath)
                    ? monitor!.DevicePath
                    : Localizer.Format("ProfileTooltipDisplayN", i + 1);

            var connector = OutputTechnologyName(path.OutputTechnology);
            builder.AppendLine(Localizer.Format("ProfileTooltipDisplayTitle", displayName, connector));

            var width = sourceMode?.Source?.Width ?? targetMode?.Target?.ActiveWidth ?? 0;
            var height = sourceMode?.Source?.Height ?? targetMode?.Target?.ActiveHeight ?? 0;
            var refresh = targetMode?.Target is not null
                ? FormatRefresh(targetMode.Target.VSyncNumerator, targetMode.Target.VSyncDenominator)
                : FormatRefresh(path.RefreshNumerator, path.RefreshDenominator);
            var position = sourceMode?.Source is not null
                ? Localizer.Format("ProfileTooltipPosition", sourceMode.Source.PositionX, sourceMode.Source.PositionY)
                : Localizer.Format("ProfileTooltipPosition", 0, 0);

            var primary = sourceMode?.Source is { PositionX: 0, PositionY: 0 };
            var modeLine = Localizer.Format("ProfileTooltipMode", width, height, refresh);
            builder.AppendLine(primary
                ? $"  {modeLine}, {position}, {Localizer.Get("ProfileTooltipPrimary")}"
                : $"  {modeLine}, {position}");

            var tech = new List<string>();
            if (sourceMode?.Source is not null)
            {
                tech.Add(Localizer.Format("ProfileTooltipPixelFormat", PixelFormatName(sourceMode.Source.PixelFormat)));
            }

            if (targetMode?.Target is not null)
            {
                tech.Add(Localizer.Format(
                    "ProfileTooltipPixelClock",
                    ((double)targetMode.Target.PixelRate / 1_000_000).ToString("0.##", Localizer.Instance.Culture)));
            }

            if (monitor is not null && (monitor.EdidManufactureId != 0 || monitor.EdidProductCodeId != 0))
            {
                tech.Add(Localizer.Format(
                    "ProfileTooltipEdid",
                    $"{monitor.EdidManufactureId:X4}:{monitor.EdidProductCodeId:X4}"));
            }

            if (monitor is { HdrSupported: true, HdrEnabled: not null })
            {
                var hdrState = monitor.HdrEnabled.Value
                    ? Localizer.Get("Enabled")
                    : Localizer.Get("Disabled");
                var hdrKey = monitor.HdrLegacy == true
                    ? "ProfileTooltipAdvancedColor"
                    : "ProfileTooltipHdr";
                tech.Add(Localizer.Format(hdrKey, hdrState));
            }

            if (tech.Count > 0)
            {
                builder.AppendLine("  " + string.Join(", ", tech));
            }
        }

        return builder.ToString().TrimEnd();
    }

    private static string FormatMonitorSummary(MonitorProfileFile profile)
    {
        var builder = new StringBuilder();
        var monitors = profile.Monitors ?? new List<MonitorConfigFile>();
        var enabledCount = monitors.Count(monitor => monitor.Enabled);

        builder.AppendLine(Localizer.Format("ProfileTooltipDisplays", enabledCount));

        foreach (var config in monitors)
        {
            var displayName = !string.IsNullOrWhiteSpace(config.Monitor.FriendlyName)
                ? config.Monitor.FriendlyName
                : !string.IsNullOrWhiteSpace(config.Monitor.DevicePath)
                    ? config.Monitor.DevicePath
                    : Localizer.Get("MonitorLabel");

            var connector = OutputTechnologyName(config.Monitor.OutputTechnology);
            var title = string.IsNullOrWhiteSpace(connector)
                ? displayName
                : Localizer.Format("ProfileTooltipDisplayTitle", displayName, connector);

            if (!config.Enabled)
            {
                builder.AppendLine($"{title} — {Localizer.Get("Disabled")}");
                continue;
            }

            builder.AppendLine(title);
            var modeLine = Localizer.Format(
                "ProfileTooltipMode",
                config.Width,
                config.Height,
                config.RefreshHz.ToString("0.##", Localizer.Instance.Culture));
            var position = Localizer.Format("ProfileTooltipPosition", config.X, config.Y);
            builder.AppendLine(config.Primary
                ? $"  {modeLine}, {position}, {Localizer.Get("ProfileTooltipPrimary")}"
                : $"  {modeLine}, {position}");

            if (config.Monitor.HdrSupported == true && config.HdrEnabled.HasValue)
            {
                var hdrState = config.HdrEnabled.Value
                    ? Localizer.Get("Enabled")
                    : Localizer.Get("Disabled");
                var hdrKey = config.Monitor.HdrLegacy == true
                    ? "ProfileTooltipAdvancedColor"
                    : "ProfileTooltipHdr";
                builder.AppendLine("  " + Localizer.Format(hdrKey, hdrState));
            }
        }

        var audioName = string.IsNullOrWhiteSpace(profile.AudioDevice?.Name)
            ? profile.AudioDevice?.Id
            : profile.AudioDevice!.Name;
        builder.AppendLine("  " + (string.IsNullOrWhiteSpace(audioName)
            ? Localizer.Get("ProfileTooltipAudioOff")
            : Localizer.Format("ProfileTooltipAudio", audioName)));

        if (profile.AudioBlacklist is { Count: > 0 })
        {
            var blacklist = string.Join(
                ", ",
                profile.AudioBlacklist.Select(device =>
                    string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name));
            builder.AppendLine("  " + Localizer.Format("ProfileTooltipAudioSkip", blacklist));
        }

        return builder.ToString().TrimEnd();
    }

    private static string FormatRefresh(uint numerator, uint denominator)
    {
        if (denominator == 0)
        {
            return "?";
        }

        var value = (double)numerator / denominator;
        return value.ToString("0.##", Localizer.Instance.Culture);
    }

    private static string OutputTechnologyName(uint technology) => technology switch
    {
        0 => "HD15",
        1 => "S-Video",
        2 => "Composite",
        3 => "Component",
        4 => "DVI",
        5 => "HDMI",
        6 => "LVDS",
        8 => "D-Jpn",
        9 => "SDI",
        10 => "DisplayPort",
        11 => "DisplayPort",
        12 => "UDI",
        13 => "UDI",
        14 => "SDTV",
        15 => "Miracast",
        16 => "Indirect",
        17 => "Indirect",
        0x80000000 => "Internal",
        _ => "Other",
    };

    private static string PixelFormatName(uint format) => format switch
    {
        1 => "8 bpp",
        2 => "16 bpp",
        3 => "24 bpp",
        4 => "32 bpp",
        5 => "Non-GDI",
        _ => format.ToString(),
    };
}
