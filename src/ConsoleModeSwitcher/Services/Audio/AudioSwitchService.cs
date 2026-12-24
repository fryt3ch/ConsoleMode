namespace ConsoleModeSwitcher.Services;

public static class AudioSwitchService
{
    private static readonly object Gate = new();

    private static readonly HashSet<string> KnownActiveIds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, DateTime> NewlyActiveIds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan NewDeviceWindow = TimeSpan.FromSeconds(10);

    private static AudioEndpointRef? _pendingTarget;
    private static HashSet<string>? _pendingBlacklist;
    private static bool _pendingLogged;
    private static AudioEndpointRef? _sessionSnapshot;
    private static bool _switchedThisSession;
    private static AudioEndpointRef? _protectedDevice;
    private static bool _restoreAttemptLogged;
    private static bool _trackingInitialized;

    public static IReadOnlyList<AudioDeviceInfo> GetDevices() =>
        AudioDeviceNative.EnumerateRenderDevices();

    public static AudioEndpointRef? GetDefaultOutput() =>
        AudioDeviceNative.GetDefaultOutput();

    public static void BeginSession()
    {
        lock (Gate)
        {
            _sessionSnapshot = AudioDeviceNative.GetDefaultOutput();
            _switchedThisSession = false;
            ClearPendingLocked();
            ResetTrackingLocked();
        }
    }

    public static void EndSession()
    {
        AudioEndpointRef? restore = null;

        lock (Gate)
        {
            if (_switchedThisSession && _sessionSnapshot is not null)
            {
                restore = _sessionSnapshot;
            }

            _sessionSnapshot = null;
            _switchedThisSession = false;
            ClearPendingLocked();
            ClearTrackingLocked();
        }

        if (restore is not null)
        {
            SetDefaultSafe(restore, "restore");
        }
    }

    public static void ApplyProfile(AudioEndpointRef? target, IReadOnlyList<AudioEndpointRef>? blacklist)
    {
        lock (Gate)
        {
            ApplyProfileLocked(target, blacklist);
        }
    }

    public static void ProcessPending()
    {
        lock (Gate)
        {
            var devices = AudioDeviceNative.EnumerateRenderDevices();
            SyncTrackingLocked(devices);

            if (_pendingTarget is null || _pendingBlacklist is null)
            {
                return;
            }

            var current = AudioDeviceNative.GetDefaultOutput();

            if (_protectedDevice is not null)
            {
                if (!IsActiveDevice(devices, _protectedDevice.Id))
                {
                    AppLogger.Info(
                        $"Blacklisted audio device '{DeviceName(_protectedDevice)}' is no longer active - resuming deferred switch.");
                    _protectedDevice = null;
                    _restoreAttemptLogged = false;
                }
                else if (current is not null)
                {
                    if (IdEquals(current.Id, _protectedDevice.Id))
                    {
                        return;
                    }

                    if (_pendingBlacklist.Contains(current.Id))
                    {
                        SetProtectedLocked(current);
                        return;
                    }

                    if (NewlyActiveIds.ContainsKey(current.Id))
                    {
                        if (AudioDeviceNative.SetDefaultDevice(_protectedDevice.Id, out var error))
                        {
                            NewlyActiveIds.Remove(current.Id);
                            _restoreAttemptLogged = false;
                            AppLogger.Info(
                                $"Prevented automatic audio switch to '{DeviceName(current)}' while blacklisted '{DeviceName(_protectedDevice)}' is active.");
                        }
                        else if (!_restoreAttemptLogged)
                        {
                            _restoreAttemptLogged = true;
                            AppLogger.Warn(
                                $"Failed to restore blacklisted audio device '{DeviceName(_protectedDevice)}' after automatic switch to '{DeviceName(current)}' ({error}).");
                        }

                        return;
                    }

                    AppLogger.Info(
                        $"Audio output changed to '{DeviceName(current)}' while blacklisted '{DeviceName(_protectedDevice)}' is active - treating as manual.");
                    _protectedDevice = null;
                    _restoreAttemptLogged = false;
                }
                else
                {
                    return;
                }
            }

            if (current is not null && _pendingBlacklist.Contains(current.Id))
            {
                SetProtectedLocked(current);
                return;
            }

            ApplyTargetLocked(_pendingTarget, current, _pendingBlacklist);
        }
    }

    public static void ClearPending()
    {
        lock (Gate)
        {
            ClearPendingLocked();
        }
    }

    private static void ApplyProfileLocked(
        AudioEndpointRef? target,
        IReadOnlyList<AudioEndpointRef>? blacklist)
    {
        if (target is null || string.IsNullOrWhiteSpace(target.Id))
        {
            ClearPendingLocked();
            return;
        }

        var blacklistIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (blacklist is not null)
        {
            foreach (var device in blacklist)
            {
                if (!string.IsNullOrWhiteSpace(device.Id))
                {
                    blacklistIds.Add(device.Id);
                }
            }
        }

        var devices = AudioDeviceNative.EnumerateRenderDevices();
        SyncTrackingLocked(devices);
        var current = AudioDeviceNative.GetDefaultOutput();

        if (current is not null && blacklistIds.Contains(current.Id))
        {
            _pendingTarget = target;
            _pendingBlacklist = blacklistIds;
            _pendingLogged = true;
            SetProtectedLocked(current);
            AppLogger.Info(
                $"Audio switch deferred: blacklisted device '{DeviceName(current)}' is the current output.");
            return;
        }

        if (blacklistIds.Count > 0 && current is not null && NewlyActiveIds.ContainsKey(current.Id))
        {
            var candidate = PickProtectedDevice(blacklistIds, devices);
            if (candidate is not null)
            {
                _pendingTarget = target;
                _pendingBlacklist = blacklistIds;
                _pendingLogged = true;
                SetProtectedLocked(candidate);

                if (AudioDeviceNative.SetDefaultDevice(candidate.Id, out var error))
                {
                    NewlyActiveIds.Remove(current.Id);
                    AppLogger.Info(
                        $"Prevented automatic audio switch to '{DeviceName(current)}' while blacklisted '{DeviceName(candidate)}' is active.");
                }
                else
                {
                    _restoreAttemptLogged = true;
                    AppLogger.Warn(
                        $"Failed to restore blacklisted audio device '{DeviceName(candidate)}' after automatic switch to '{DeviceName(current)}' ({error}).");
                }

                return;
            }
        }

        ClearPendingLocked();
        ApplyTargetLocked(target, current, blacklistIds);
    }

    private static void ApplyTargetLocked(
        AudioEndpointRef target,
        AudioEndpointRef? current,
        HashSet<string>? blacklist)
    {
        if (current is not null &&
            string.Equals(current.Id, target.Id, StringComparison.OrdinalIgnoreCase))
        {
            ClearPendingLocked();
            return;
        }

        var state = AudioDeviceNative.GetDeviceState(target.Id);
        if (state != AudioDeviceState.Active)
        {
            if (!_pendingLogged)
            {
                _pendingLogged = true;
                AppLogger.Info(
                    $"Audio device '{DeviceName(target)}' is not available yet - retrying later.");
            }

            _pendingTarget = target;
            _pendingBlacklist = blacklist ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return;
        }

        if (AudioDeviceNative.SetDefaultDevice(target.Id, out var error))
        {
            _switchedThisSession = true;
            ClearPendingLocked();
            AppLogger.Info($"Audio output switched to '{DeviceName(target)}'.");
        }
        else
        {
            if (!_pendingLogged)
            {
                _pendingLogged = true;
                AppLogger.Warn(
                    $"Failed to switch audio output to '{DeviceName(target)}' ({error}).");
            }

            _pendingTarget = target;
            _pendingBlacklist = blacklist ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static bool TryRestoreDefault(AudioEndpointRef? device)
    {
        if (device is null || string.IsNullOrWhiteSpace(device.Id))
        {
            return true;
        }

        return SetDefaultSafe(device, "restore");
    }

    private static bool SetDefaultSafe(AudioEndpointRef device, string reason)
    {
        var state = AudioDeviceNative.GetDeviceState(device.Id);
        if (state != AudioDeviceState.Active)
        {
            AppLogger.Warn(
                $"Cannot {reason} audio device '{DeviceName(device)}': it is not available.");
            return false;
        }

        if (AudioDeviceNative.SetDefaultDevice(device.Id, out var error))
        {
            AppLogger.Info($"Audio output {reason}: '{DeviceName(device)}'.");
            return true;
        }

        AppLogger.Warn($"Failed to {reason} audio device '{DeviceName(device)}' ({error}).");
        return false;
    }

    private static void ClearPendingLocked()
    {
        _pendingTarget = null;
        _pendingBlacklist = null;
        _pendingLogged = false;
        _protectedDevice = null;
        _restoreAttemptLogged = false;
    }

    private static void SetProtectedLocked(AudioEndpointRef device)
    {
        if (_protectedDevice is not null && IdEquals(_protectedDevice.Id, device.Id))
        {
            return;
        }

        _protectedDevice = new AudioEndpointRef { Id = device.Id, Name = device.Name };
        _restoreAttemptLogged = false;
    }

    private static AudioEndpointRef? PickProtectedDevice(
        HashSet<string> blacklistIds,
        IReadOnlyList<AudioDeviceInfo> devices)
    {
        if (_sessionSnapshot is not null &&
            blacklistIds.Contains(_sessionSnapshot.Id) &&
            IsActiveDevice(devices, _sessionSnapshot.Id))
        {
            return _sessionSnapshot;
        }

        foreach (var id in blacklistIds)
        {
            var device = devices.FirstOrDefault(item =>
                IdEquals(item.Id, id) && item.State == AudioDeviceState.Active);
            if (device is not null)
            {
                return new AudioEndpointRef { Id = device.Id, Name = device.Name };
            }
        }

        return null;
    }

    private static bool IsActiveDevice(IReadOnlyList<AudioDeviceInfo> devices, string deviceId)
    {
        foreach (var device in devices)
        {
            if (IdEquals(device.Id, deviceId) && device.State == AudioDeviceState.Active)
            {
                return true;
            }
        }

        return false;
    }

    private static void ResetTrackingLocked()
    {
        ClearTrackingLocked();
        var devices = AudioDeviceNative.EnumerateRenderDevices();
        foreach (var device in devices)
        {
            if (device.State == AudioDeviceState.Active && !string.IsNullOrWhiteSpace(device.Id))
            {
                KnownActiveIds.Add(device.Id);
            }
        }

        _trackingInitialized = true;
    }

    private static void ClearTrackingLocked()
    {
        KnownActiveIds.Clear();
        NewlyActiveIds.Clear();
        _trackingInitialized = false;
    }

    private static void SyncTrackingLocked(IReadOnlyList<AudioDeviceInfo> devices)
    {
        if (!_trackingInitialized)
        {
            foreach (var device in devices)
            {
                if (device.State == AudioDeviceState.Active && !string.IsNullOrWhiteSpace(device.Id))
                {
                    KnownActiveIds.Add(device.Id);
                }
            }

            _trackingInitialized = true;
            return;
        }

        var now = DateTime.UtcNow;
        var activeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var device in devices)
        {
            if (device.State != AudioDeviceState.Active || string.IsNullOrWhiteSpace(device.Id))
            {
                continue;
            }

            activeIds.Add(device.Id);
            if (KnownActiveIds.Add(device.Id))
            {
                NewlyActiveIds[device.Id] = now;
            }
        }

        foreach (var id in KnownActiveIds.Where(id => !activeIds.Contains(id)).ToList())
        {
            KnownActiveIds.Remove(id);
            NewlyActiveIds.Remove(id);
        }

        foreach (var id in NewlyActiveIds
                     .Where(pair => now - pair.Value > NewDeviceWindow)
                     .Select(pair => pair.Key)
                     .ToList())
        {
            NewlyActiveIds.Remove(id);
        }
    }

    private static bool IdEquals(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string DeviceName(AudioEndpointRef device) =>
        string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name;
}
