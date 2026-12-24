namespace ConsoleMode.Features.Audio;

public sealed class AudioSessionService
{
    private readonly object _gate = new();
    private readonly IAudioDeviceGateway _deviceGateway;
    private readonly AudioDeviceTracker _tracker = new();

    private AudioEndpointRef? _pendingTarget;
    private HashSet<string>? _pendingBlacklist;
    private bool _pendingLogged;
    private AudioEndpointRef? _sessionSnapshot;
    private bool _switchedThisSession;
    private AudioEndpointRef? _protectedDevice;
    private bool _restoreAttemptLogged;

    public AudioSessionService() : this(new AudioDeviceGateway())
    {
    }

    internal AudioSessionService(IAudioDeviceGateway deviceGateway)
    {
        _deviceGateway = deviceGateway;
    }

    public IReadOnlyList<AudioDeviceInfo> GetDevices() =>
        _deviceGateway.EnumerateRenderDevices();

    public AudioEndpointRef? GetDefaultOutput() =>
        _deviceGateway.GetDefaultOutput();

    public void BeginSession()
    {
        lock (_gate)
        {
            _sessionSnapshot = _deviceGateway.GetDefaultOutput();
            _switchedThisSession = false;
            ClearPendingLocked();
            ResetTrackingLocked();
        }
    }

    public void EndSession()
    {
        AudioEndpointRef? restore = null;

        lock (_gate)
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

    public void ApplyProfile(AudioEndpointRef? target, IReadOnlyList<AudioEndpointRef>? blacklist)
    {
        lock (_gate)
        {
            ApplyProfileLocked(target, blacklist);
        }
    }

    public void ProcessPending()
    {
        lock (_gate)
        {
            var devices = _deviceGateway.EnumerateRenderDevices();
            _tracker.Sync(devices);

            if (_pendingTarget is null || _pendingBlacklist is null)
            {
                return;
            }

            var current = _deviceGateway.GetDefaultOutput();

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

                    if (_tracker.IsNewlyActive(current.Id))
                    {
                        if (_deviceGateway.SetDefaultDevice(_protectedDevice.Id, out var error))
                        {
                            _tracker.RemoveNewlyActive(current.Id);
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

    public void ClearPending()
    {
        lock (_gate)
        {
            ClearPendingLocked();
        }
    }

    public bool TryRestoreDefault(AudioEndpointRef? device)
    {
        if (device is null || string.IsNullOrWhiteSpace(device.Id))
        {
            return true;
        }

        return SetDefaultSafe(device, "restore");
    }

    private void ApplyProfileLocked(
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

        var devices = _deviceGateway.EnumerateRenderDevices();
        _tracker.Sync(devices);
        var current = _deviceGateway.GetDefaultOutput();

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

        if (blacklistIds.Count > 0 && current is not null && _tracker.IsNewlyActive(current.Id))
        {
            var candidate = PickProtectedDevice(blacklistIds, devices);
            if (candidate is not null)
            {
                _pendingTarget = target;
                _pendingBlacklist = blacklistIds;
                _pendingLogged = true;
                SetProtectedLocked(candidate);

                if (_deviceGateway.SetDefaultDevice(candidate.Id, out var error))
                {
                    _tracker.RemoveNewlyActive(current.Id);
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

    private void ApplyTargetLocked(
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

        var state = _deviceGateway.GetDeviceState(target.Id);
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

        if (_deviceGateway.SetDefaultDevice(target.Id, out var error))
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

    private bool SetDefaultSafe(AudioEndpointRef device, string reason)
    {
        var state = _deviceGateway.GetDeviceState(device.Id);
        if (state != AudioDeviceState.Active)
        {
            AppLogger.Warn(
                $"Cannot {reason} audio device '{DeviceName(device)}': it is not available.");
            return false;
        }

        if (_deviceGateway.SetDefaultDevice(device.Id, out var error))
        {
            AppLogger.Info($"Audio output {reason}: '{DeviceName(device)}'.");
            return true;
        }

        AppLogger.Warn($"Failed to {reason} audio device '{DeviceName(device)}' ({error}).");
        return false;
    }

    private void ClearPendingLocked()
    {
        _pendingTarget = null;
        _pendingBlacklist = null;
        _pendingLogged = false;
        _protectedDevice = null;
        _restoreAttemptLogged = false;
    }

    private void SetProtectedLocked(AudioEndpointRef device)
    {
        if (_protectedDevice is not null && IdEquals(_protectedDevice.Id, device.Id))
        {
            return;
        }

        _protectedDevice = new AudioEndpointRef { Id = device.Id, Name = device.Name };
        _restoreAttemptLogged = false;
    }

    private AudioEndpointRef? PickProtectedDevice(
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

    private void ResetTrackingLocked()
    {
        _tracker.Reset(_deviceGateway.EnumerateRenderDevices());
    }

    private void ClearTrackingLocked()
    {
        _tracker.Clear();
    }

    private static bool IdEquals(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string DeviceName(AudioEndpointRef device) =>
        string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name;
}
