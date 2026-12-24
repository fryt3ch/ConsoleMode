using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Desktop;

public static class DesktopLayoutService
{
    public static bool TryCapture(out DisplayProfileFile? profile, out string? error)
    {
        profile = null;
        error = null;

        try
        {
            if (!DisplayConfigNative.TryQuery(
                    DisplayConfigNative.QdcOnlyActivePaths,
                    out var rawPaths,
                    out var rawModes,
                    out var queryError))
            {
                error = $"QueryDisplayConfig failed ({queryError}).";
                AppLogger.Warn($"Display capture failed: {error}");
                return false;
            }

            var (paths, modes) = DesktopLayoutConverter.Compact(rawPaths, rawModes);
            if (paths.Length == 0 || modes.Length == 0)
            {
                error = "No active display paths were found.";
                AppLogger.Warn($"Display capture failed: {error}");
                return false;
            }

            var file = new DisplayProfileFile
            {
                CreatedUtc = DateTime.UtcNow,
            };

            foreach (var mode in modes)
            {
                var model = new DisplayModeModel
                {
                    InfoType = mode.InfoType,
                    Id = mode.Id,
                    AdapterLow = mode.AdapterId.LowPart,
                    AdapterHigh = mode.AdapterId.HighPart,
                };

                if (mode.InfoType == DisplayConfigNative.ModeInfoTypeTarget)
                {
                    model.Target = new DisplayTargetModeModel
                    {
                        PixelRate = mode.TargetMode.TargetVideoSignalInfo.PixelRate,
                        HSyncNumerator = mode.TargetMode.TargetVideoSignalInfo.HSyncFreq.Numerator,
                        HSyncDenominator = mode.TargetMode.TargetVideoSignalInfo.HSyncFreq.Denominator,
                        VSyncNumerator = mode.TargetMode.TargetVideoSignalInfo.VSyncFreq.Numerator,
                        VSyncDenominator = mode.TargetMode.TargetVideoSignalInfo.VSyncFreq.Denominator,
                        ActiveWidth = mode.TargetMode.TargetVideoSignalInfo.ActiveSize.Cx,
                        ActiveHeight = mode.TargetMode.TargetVideoSignalInfo.ActiveSize.Cy,
                        TotalWidth = mode.TargetMode.TargetVideoSignalInfo.TotalSize.Cx,
                        TotalHeight = mode.TargetMode.TargetVideoSignalInfo.TotalSize.Cy,
                        VideoStandard = mode.TargetMode.TargetVideoSignalInfo.VideoStandard,
                        ScanLineOrdering = mode.TargetMode.TargetVideoSignalInfo.ScanLineOrdering,
                    };

                    var targetName = DisplayConfigNative.TryGetTargetName(mode.AdapterId, mode.Id);
                    if (targetName is not null)
                    {
                        model.Monitor = new DisplayMonitorModel
                        {
                            EdidManufactureId = targetName.Value.EdidManufactureId,
                            EdidProductCodeId = targetName.Value.EdidProductCodeId,
                            DevicePath = targetName.Value.MonitorDevicePath ?? string.Empty,
                            FriendlyName = targetName.Value.MonitorFriendlyDeviceName ?? string.Empty,
                            OutputTechnology = targetName.Value.OutputTechnology,
                        };

                        var hdr = DisplayConfigNative.TryGetHdrState(mode.AdapterId, mode.Id);
                        if (hdr is not null)
                        {
                            model.Monitor.HdrSupported = hdr.Value.Supported;
                            model.Monitor.HdrEnabled = hdr.Value.Enabled;
                            model.Monitor.HdrActive = hdr.Value.Active;
                            model.Monitor.HdrLegacy = hdr.Value.Legacy;
                        }
                    }
                }
                else if (mode.InfoType == DisplayConfigNative.ModeInfoTypeSource)
                {
                    model.Source = new DisplaySourceModeModel
                    {
                        Width = mode.SourceMode.Width,
                        Height = mode.SourceMode.Height,
                        PixelFormat = mode.SourceMode.PixelFormat,
                        PositionX = mode.SourceMode.Position.X,
                        PositionY = mode.SourceMode.Position.Y,
                    };
                }
                else
                {
                    continue;
                }

                file.Modes.Add(model);
            }

            foreach (var path in paths)
            {
                file.Paths.Add(new DisplayPathModel
                {
                    SourceAdapterLow = path.SourceInfo.AdapterId.LowPart,
                    SourceAdapterHigh = path.SourceInfo.AdapterId.HighPart,
                    SourceId = path.SourceInfo.Id,
                    SourceModeIndex = path.SourceInfo.ModeInfoIdx,
                    SourceStatusFlags = path.SourceInfo.StatusFlags,
                    TargetAdapterLow = path.TargetInfo.AdapterId.LowPart,
                    TargetAdapterHigh = path.TargetInfo.AdapterId.HighPart,
                    TargetId = path.TargetInfo.Id,
                    TargetModeIndex = path.TargetInfo.ModeInfoIdx,
                    OutputTechnology = path.TargetInfo.OutputTechnology,
                    Rotation = path.TargetInfo.Rotation,
                    Scaling = path.TargetInfo.Scaling,
                    RefreshNumerator = path.TargetInfo.RefreshRate.Numerator,
                    RefreshDenominator = path.TargetInfo.RefreshRate.Denominator,
                    ScanLineOrdering = path.TargetInfo.ScanLineOrdering,
                    TargetAvailable = path.TargetInfo.TargetAvailable,
                    TargetStatusFlags = path.TargetInfo.StatusFlags,
                    Flags = path.Flags,
                });
            }

            profile = file;
            AppLogger.Info($"Captured display profile: {file.Paths.Count} path(s), {file.Modes.Count} mode(s).");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            AppLogger.Error("Failed to capture display profile", ex);
            return false;
        }
    }

    public static bool TryApply(DisplayProfileFile profile, out string? error)
    {
        error = null;

        try
        {
            if (!DesktopLayoutConverter.TryToNative(profile, out var paths, out var modes, out var conversionError))
            {
                error = conversionError;
                AppLogger.Warn($"Display profile is invalid: {conversionError}");
                return false;
            }

            var hasCurrent = DisplayConfigNative.TryQuery(
                DisplayConfigNative.QdcAllPaths,
                out var currentPaths,
                out var currentModes,
                out var queryError);

            if (hasCurrent)
            {
                var currentTargets = DesktopLayoutMatcher.BuildTargets(currentModes);

                DesktopLayoutMatcher.MatchAdapterIds(paths, modes, currentPaths);
                if (DisplayConfigNative.TrySet(paths, modes, out var setError))
                {
                    AppLogger.Info("Applied display profile using adapter-id matching.");
                    DesktopHdrApplier.ApplyHdrStates(profile);
                    return true;
                }

                if (!DesktopLayoutConverter.TryToNative(profile, out paths, out modes, out _))
                {
                    error = conversionError;
                    return false;
                }

                DesktopLayoutMatcher.MatchMonitors(profile, paths, modes, currentPaths, currentTargets);
                if (DisplayConfigNative.TrySet(paths, modes, out setError))
                {
                    AppLogger.Info("Applied display profile using monitor matching.");
                    DesktopHdrApplier.ApplyHdrStates(profile);
                    return true;
                }

                if (!DesktopLayoutConverter.TryToNative(profile, out paths, out modes, out _))
                {
                    error = conversionError;
                    return false;
                }

                DesktopLayoutMatcher.MatchAdapterIdsRadical(paths, modes, currentPaths);
                if (DisplayConfigNative.TrySet(paths, modes, out setError))
                {
                    AppLogger.Info("Applied display profile using adapter-id replacement.");
                    DesktopHdrApplier.ApplyHdrStates(profile);
                    return true;
                }

                error = $"SetDisplayConfig failed ({setError}). QueryDisplayConfig error: {queryError}.";
            }
            else
            {
                if (DisplayConfigNative.TrySet(paths, modes, out var setError))
                {
                    AppLogger.Info("Applied display profile without adapter matching.");
                    DesktopHdrApplier.ApplyHdrStates(profile);
                    return true;
                }

                error = $"SetDisplayConfig failed ({setError}). QueryDisplayConfig error: {queryError}.";
            }

            AppLogger.Warn($"Failed to apply display profile: {error}");
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            AppLogger.Error("Failed to apply display profile", ex);
            return false;
        }
    }
}
