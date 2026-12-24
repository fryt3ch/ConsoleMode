namespace ConsoleMode.Features.Audio;

internal sealed class AudioDeviceTracker
{
    private static readonly TimeSpan NewDeviceWindow = TimeSpan.FromSeconds(10);

    private readonly HashSet<string> _knownActiveIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _newlyActiveIds = new(StringComparer.OrdinalIgnoreCase);

    private bool _initialized;

    public void Reset(IReadOnlyList<AudioDeviceInfo> devices)
    {
        Clear();
        foreach (var device in devices)
        {
            if (device.State == AudioDeviceState.Active && !string.IsNullOrWhiteSpace(device.Id))
            {
                _knownActiveIds.Add(device.Id);
            }
        }

        _initialized = true;
    }

    public void Clear()
    {
        _knownActiveIds.Clear();
        _newlyActiveIds.Clear();
        _initialized = false;
    }

    public bool IsNewlyActive(string deviceId) => _newlyActiveIds.ContainsKey(deviceId);

    public void RemoveNewlyActive(string deviceId) => _newlyActiveIds.Remove(deviceId);

    public void Sync(IReadOnlyList<AudioDeviceInfo> devices)
    {
        if (!_initialized)
        {
            foreach (var device in devices)
            {
                if (device.State == AudioDeviceState.Active && !string.IsNullOrWhiteSpace(device.Id))
                {
                    _knownActiveIds.Add(device.Id);
                }
            }

            _initialized = true;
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
            if (_knownActiveIds.Add(device.Id))
            {
                _newlyActiveIds[device.Id] = now;
            }
        }

        foreach (var id in _knownActiveIds.Where(id => !activeIds.Contains(id)).ToList())
        {
            _knownActiveIds.Remove(id);
            _newlyActiveIds.Remove(id);
        }

        foreach (var id in _newlyActiveIds
                     .Where(pair => now - pair.Value > NewDeviceWindow)
                     .Select(pair => pair.Key)
                     .ToList())
        {
            _newlyActiveIds.Remove(id);
        }
    }
}
