using ConsoleMode.Features.Audio;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class AudioSessionServiceTests
{
    private static AudioEndpointRef Endpoint(string id, string name) => new() { Id = id, Name = name };

    [Fact]
    public void ApplyProfile_AndEndSession_RestoresPreviousOutput()
    {
        var gateway = new FakeAudioGateway();
        gateway.AddDevice("A", AudioDeviceState.Active, "Speakers");
        gateway.AddDevice("B", AudioDeviceState.Active, "TV");
        gateway.SetDefault("A");
        var service = new AudioSessionService(gateway);

        service.BeginSession();
        service.ApplyProfile(Endpoint("B", "TV"), Array.Empty<AudioEndpointRef>());

        Assert.Equal("B", service.GetDefaultOutput()?.Id);

        service.EndSession();

        Assert.Equal("A", service.GetDefaultOutput()?.Id);
    }

    [Fact]
    public void ApplyProfile_DoesNotRestoreWhenOutputDidNotChange()
    {
        var gateway = new FakeAudioGateway();
        gateway.AddDevice("A", AudioDeviceState.Active, "Speakers");
        gateway.SetDefault("A");
        var service = new AudioSessionService(gateway);

        service.BeginSession();
        service.ApplyProfile(Endpoint("A", "Speakers"), Array.Empty<AudioEndpointRef>());
        service.EndSession();

        Assert.Equal("A", service.GetDefaultOutput()?.Id);
        Assert.Equal(0, gateway.SetDefaultCalls);
    }

    [Fact]
    public void ApplyProfile_DefersWhileBlacklistedOutputIsCurrent_ThenResumes()
    {
        var gateway = new FakeAudioGateway();
        gateway.AddDevice("A", AudioDeviceState.Active, "Headphones");
        gateway.AddDevice("B", AudioDeviceState.Active, "TV");
        gateway.AddDevice("C", AudioDeviceState.Active, "Other");
        gateway.SetDefault("A");
        var service = new AudioSessionService(gateway);

        service.BeginSession();
        service.ApplyProfile(Endpoint("B", "TV"), [Endpoint("A", "Headphones")]);

        Assert.Equal("A", service.GetDefaultOutput()?.Id);
        Assert.Equal(0, gateway.SetDefaultCalls);

        service.ProcessPending();
        Assert.Equal("A", service.GetDefaultOutput()?.Id);

        gateway.SetDeviceState("A", AudioDeviceState.Unplugged);
        gateway.SetDefault("C");
        service.ProcessPending();

        Assert.Equal("B", service.GetDefaultOutput()?.Id);
        Assert.Equal(1, gateway.SetDefaultCalls);
    }

    [Fact]
    public void ApplyProfile_PreventsAutomaticSwitchToNewDeviceWhileBlacklistedActive()
    {
        var gateway = new FakeAudioGateway();
        gateway.AddDevice("A", AudioDeviceState.Active, "Headphones");
        gateway.AddDevice("B", AudioDeviceState.Active, "TV");
        gateway.SetDefault("A");
        var service = new AudioSessionService(gateway);

        service.BeginSession();
        service.ApplyProfile(Endpoint("B", "TV"), [Endpoint("A", "Headphones")]);

        gateway.AddDevice("D", AudioDeviceState.Active, "Soundbar");
        gateway.SetDefault("D");
        service.ProcessPending();

        Assert.Equal("A", service.GetDefaultOutput()?.Id);
        Assert.Equal(1, gateway.SetDefaultCalls);
    }

    [Fact]
    public void ApplyProfile_RetriesPendingSwitchWhenTargetBecomesActive()
    {
        var gateway = new FakeAudioGateway();
        gateway.AddDevice("A", AudioDeviceState.Active, "Speakers");
        gateway.AddDevice("B", AudioDeviceState.NotPresent, "TV");
        gateway.SetDefault("A");
        var service = new AudioSessionService(gateway);

        service.BeginSession();
        service.ApplyProfile(Endpoint("B", "TV"), Array.Empty<AudioEndpointRef>());

        Assert.Equal("A", service.GetDefaultOutput()?.Id);
        Assert.Equal(0, gateway.SetDefaultCalls);

        gateway.SetDeviceState("B", AudioDeviceState.Active);
        service.ProcessPending();

        Assert.Equal("B", service.GetDefaultOutput()?.Id);
        Assert.Equal(1, gateway.SetDefaultCalls);
    }

    private sealed class FakeAudioGateway : IAudioDeviceGateway
    {
        private readonly Dictionary<string, (string Name, AudioDeviceState State)> _devices =
            new(StringComparer.OrdinalIgnoreCase);
        private AudioEndpointRef? _default;

        public int SetDefaultCalls { get; private set; }

        public void AddDevice(string id, AudioDeviceState state, string name)
        {
            _devices[id] = (name, state);
        }

        public void SetDeviceState(string id, AudioDeviceState state)
        {
            if (_devices.TryGetValue(id, out var device))
            {
                _devices[id] = (device.Name, state);
            }
        }

        public void SetDefault(string id)
        {
            if (_devices.TryGetValue(id, out var device))
            {
                _default = new AudioEndpointRef { Id = id, Name = device.Name };
            }
        }

        public IReadOnlyList<AudioDeviceInfo> EnumerateRenderDevices()
        {
            return _devices
                .Select(pair => new AudioDeviceInfo
                {
                    Id = pair.Key,
                    Name = pair.Value.Name,
                    State = pair.Value.State,
                    IsDefault = string.Equals(_default?.Id, pair.Key, StringComparison.OrdinalIgnoreCase),
                })
                .OrderByDescending(device => device.IsDefault)
                .ToList();
        }

        public AudioEndpointRef? GetDefaultOutput() =>
            _default is null ? null : new AudioEndpointRef { Id = _default.Id, Name = _default.Name };

        public AudioDeviceState GetDeviceState(string deviceId) =>
            _devices.TryGetValue(deviceId, out var device) ? device.State : AudioDeviceState.NotPresent;

        public bool SetDefaultDevice(string deviceId, out int error)
        {
            SetDefaultCalls++;
            error = 0;

            if (!_devices.TryGetValue(deviceId, out var device) || device.State != AudioDeviceState.Active)
            {
                error = 2;
                return false;
            }

            _default = new AudioEndpointRef { Id = deviceId, Name = device.Name };
            return true;
        }
    }
}
