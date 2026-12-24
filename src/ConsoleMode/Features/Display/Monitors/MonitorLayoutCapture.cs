using ConsoleMode.Features.Display.Native;

namespace ConsoleMode.Features.Display.Monitors;

public static class MonitorLayoutCapture
{
    public static bool TryCaptureCurrent(out MonitorProfileFile? draft)
    {
        draft = null;

        try
        {
            if (!DisplayConfigNative.TryQuery(
                    DisplayConfigNative.QdcOnlyActivePaths,
                    out var paths,
                    out var modes,
                    out var error))
            {
                AppLogger.Warn($"Failed to capture the current display layout ({error}).");
                return false;
            }

            var configs = new List<MonitorConfigFile>();

            foreach (var path in paths)
            {
                if ((path.Flags & DisplayConfigNative.PathActive) == 0)
                {
                    continue;
                }

                var targetMode = MonitorTopology.FindMode(path.TargetInfo.ModeInfoIdx, modes, DisplayConfigNative.ModeInfoTypeTarget);
                var sourceMode = MonitorTopology.FindMode(path.SourceInfo.ModeInfoIdx, modes, DisplayConfigNative.ModeInfoTypeSource);

                if (targetMode is null || sourceMode is null)
                {
                    continue;
                }

                var targetName = DisplayConfigNative.TryGetTargetName(
                    path.TargetInfo.AdapterId,
                    path.TargetInfo.Id);
                var hdr = DisplayConfigNative.TryGetHdrState(
                    path.TargetInfo.AdapterId,
                    path.TargetInfo.Id);
                var identity = MonitorMatcher.CreateIdentity(path.TargetInfo.AdapterId, path.TargetInfo.Id, targetName, hdr);

                var signal = targetMode.Value.TargetMode.TargetVideoSignalInfo;
                var width = sourceMode.Value.SourceMode.Width;
                var height = sourceMode.Value.SourceMode.Height;
                var refresh = signal.VSyncFreq.Denominator != 0
                    ? (uint)Math.Round((double)signal.VSyncFreq.Numerator / signal.VSyncFreq.Denominator)
                    : (uint)Math.Round(
                        (double)path.TargetInfo.RefreshRate.Numerator /
                        Math.Max(1u, path.TargetInfo.RefreshRate.Denominator));

                if (width < 640 || height < 480)
                {
                    width = signal.ActiveSize.Cx;
                    height = signal.ActiveSize.Cy;
                }

                configs.Add(new MonitorConfigFile
                {
                    Monitor = identity,
                    Width = width,
                    Height = height,
                    RefreshHz = refresh == 0 ? 60 : refresh,
                    X = sourceMode.Value.SourceMode.Position.X,
                    Y = sourceMode.Value.SourceMode.Position.Y,
                    Primary = sourceMode.Value.SourceMode.Position.X == 0 &&
                              sourceMode.Value.SourceMode.Position.Y == 0,
                    Enabled = true,
                    HdrEnabled = identity.HdrSupported == true ? identity.HdrEnabled : null,
                });
            }

            if (configs.Count == 0)
            {
                return false;
            }

            var primary = configs.FirstOrDefault(config => config.Primary) ?? configs[0];
            foreach (var config in configs)
            {
                config.X -= primary.X;
                config.Y -= primary.Y;
                config.Primary = ReferenceEquals(config, primary);
            }

            draft = new MonitorProfileFile
            {
                Version = 3,
                Monitors = configs,
                CreatedUtc = DateTime.UtcNow,
            };

            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to capture the current display layout", ex);
            return false;
        }
    }
}
