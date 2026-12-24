using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Monitors;

public static class MonitorLayoutApplier
{
    public static bool TryApply(MonitorProfileFile profile, out string? error)
    {
        error = null;

        try
        {
            var enabled = (profile.Monitors ?? new List<MonitorConfigFile>())
                .Where(config => config.Enabled)
                .ToList();

            if (enabled.Count == 0)
            {
                error = "NoEnabledDisplays";
                return false;
            }

            foreach (var config in enabled)
            {
                if (config.Width < 640 || config.Height < 480 || config.RefreshHz == 0)
                {
                    error = "DisplayModeUnsupported";
                    return false;
                }
            }

            var primaryConfig = enabled.FirstOrDefault(config => config.Primary) ?? enabled[0];
            if (enabled.Count(config => config.Primary) > 1)
            {
                error = "PrimaryRequired";
                return false;
            }

            var monitors = MonitorCatalog.GetMonitors();
            if (monitors.Count == 0)
            {
                error = "MonitorNotConnected";
                return false;
            }

            var plans = new List<MonitorTargetPlan>();

            foreach (var config in enabled)
            {
                var match = monitors.FirstOrDefault(monitor =>
                    MonitorMatcher.IsSameMonitor(config.Monitor, monitor.Identity));

                if (match is null)
                {
                    if (ReferenceEquals(config, primaryConfig))
                    {
                        error = "MonitorNotConnected";
                        AppLogger.Warn(
                            $"Primary display is not connected: {MonitorMatcher.MonitorDisplayName(config.Monitor)}.");
                        return false;
                    }

                    AppLogger.Warn(
                        $"Display is not connected, skipping: {MonitorMatcher.MonitorDisplayName(config.Monitor)}.");
                    continue;
                }

                plans.Add(new MonitorTargetPlan(
                    config,
                    match,
                    config.X - primaryConfig.X,
                    config.Y - primaryConfig.Y,
                    ReferenceEquals(config, primaryConfig)));
            }

            if (plans.Count == 0)
            {
                error = "MonitorNotConnected";
                return false;
            }

            if (!plans.Any(plan => plan.IsPrimary))
            {
                plans[0].IsPrimary = true;
                plans[0].X = 0;
                plans[0].Y = 0;
            }

            if (MonitorTopology.HasOverlap(plans))
            {
                error = "LayoutOverlap";
                AppLogger.Warn("Display profile layout contains overlapping monitors.");
                return false;
            }

            if (!DisplayConfigNative.TryQuery(
                    DisplayConfigNative.QdcAllPaths,
                    out var allPaths,
                    out var allModes,
                    out var queryError))
            {
                error = "ProfileApplyFailed";
                AppLogger.Warn($"Failed to query display paths ({queryError}).");
                return false;
            }

            if (!DisplayConfigNative.TryQuery(
                    DisplayConfigNative.QdcOnlyActivePaths,
                    out var activePaths,
                    out var activeModes,
                    out var activeError))
            {
                error = "ProfileApplyFailed";
                AppLogger.Warn($"Failed to query active display paths ({activeError}).");
                return false;
            }

            var topologyChanged = MonitorTopology.NeedsTopologyChange(activePaths, activeModes, plans);
            var modeChanged = MonitorTopology.HasModeMismatch(activePaths, activeModes, plans);

            if (!topologyChanged && !modeChanged)
            {
                AppLogger.Info($"Display profile '{profile.Name}' is already applied; skipping.");
                return true;
            }

            if (topologyChanged)
            {
                if (!MonitorTopology.TryBuildConfig(allPaths, allModes, plans, out var pathArray, out var modeArray))
                {
                    error = "ProfileApplyFailed";
                    AppLogger.Warn("Failed to build the display configuration.");
                    return false;
                }

                if (!DisplayConfigNative.TrySet(pathArray, modeArray, out var setError))
                {
                    error = "ProfileApplyFailed";
                    AppLogger.Warn($"Failed to apply the display topology ({setError}).");
                    return false;
                }

                Thread.Sleep(300);

                if (!DisplayConfigNative.TryQuery(
                        DisplayConfigNative.QdcOnlyActivePaths,
                        out activePaths,
                        out activeModes,
                        out activeError))
                {
                    error = "ProfileApplyFailed";
                    AppLogger.Warn($"Failed to query active display paths ({activeError}).");
                    return false;
                }
            }

            foreach (var plan in plans)
            {
                if (!MonitorTopology.TryGetActiveState(
                        activePaths,
                        activeModes,
                        plan,
                        out var activePath,
                        out var width,
                        out var height,
                        out var refresh,
                        out _,
                        out _))
                {
                    if (plan.IsPrimary)
                    {
                        error = "MonitorNotConnected";
                        AppLogger.Warn($"Primary display did not become active: {plan.Monitor.DisplayName}.");
                        return false;
                    }

                    continue;
                }

                if (width == plan.Config.Width &&
                    height == plan.Config.Height &&
                    refresh == plan.Config.RefreshHz)
                {
                    continue;
                }

                var gdiName = DisplayConfigNative.TryGetSourceName(
                                  activePath.SourceInfo.AdapterId,
                                  activePath.SourceInfo.Id)
                              ?? DisplayConfigNative.TryFindGdiDeviceForMonitorPath(plan.Config.Monitor.DevicePath);

                if (string.IsNullOrWhiteSpace(gdiName))
                {
                    AppLogger.Warn($"Failed to resolve the display device for '{plan.Monitor.DisplayName}'.");
                    if (plan.IsPrimary)
                    {
                        error = "MonitorNotConnected";
                        return false;
                    }

                    continue;
                }

                if (!DisplayConfigNative.TryChangeDisplayMode(
                        gdiName,
                        plan.Config.Width,
                        plan.Config.Height,
                        plan.Config.RefreshHz,
                        out var changeError))
                {
                    AppLogger.Warn(
                        $"Failed to set {plan.Config.Width}x{plan.Config.Height}@{plan.Config.RefreshHz} on '{plan.Monitor.DisplayName}' ({changeError}).");

                    if (plan.IsPrimary)
                    {
                        error = "DisplayModeUnsupported";
                        return false;
                    }
                }
            }

            Thread.Sleep(800);

            if (!DisplayConfigNative.TryQuery(
                    DisplayConfigNative.QdcOnlyActivePaths,
                    out var finalPaths,
                    out var finalModes,
                    out var finalQueryError))
            {
                error = "ProfileApplyFailed";
                AppLogger.Warn($"Failed to verify the display configuration ({finalQueryError}).");
                return false;
            }

            if (MonitorTopology.NeedsTopologyChange(finalPaths, finalModes, plans) ||
                MonitorTopology.HasModeMismatch(finalPaths, finalModes, plans))
            {
                error = "ProfileApplyFailed";
                AppLogger.Warn(
                    $"Display profile '{profile.Name}' did not apply cleanly; the resulting layout differs from the profile.");
                return false;
            }

            foreach (var plan in plans)
            {
                if (plan.Config.HdrEnabled.HasValue)
                {
                    MonitorHdrApplier.ApplyHdr(plan.Monitor, plan.Config.HdrEnabled.Value);
                }
            }

            var summary = string.Join(
                ", ",
                plans.Select(plan =>
                    $"{plan.Monitor.DisplayName} {plan.Config.Width}x{plan.Config.Height}@{plan.Config.RefreshHz}{(plan.IsPrimary ? " (primary)" : string.Empty)}"));
            AppLogger.Info($"Applied display profile '{profile.Name}': {summary}.");
            return true;
        }
        catch (Exception ex)
        {
            error = "ProfileApplyFailed";
            AppLogger.Error("Failed to apply monitor profile", ex);
            return false;
        }
    }
}
