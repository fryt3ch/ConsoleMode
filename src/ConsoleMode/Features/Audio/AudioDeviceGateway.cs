namespace ConsoleMode.Features.Audio;

internal sealed class AudioDeviceGateway : IAudioDeviceGateway
{
    public IReadOnlyList<AudioDeviceInfo> EnumerateRenderDevices() =>
        AudioDeviceNative.EnumerateRenderDevices();

    public AudioEndpointRef? GetDefaultOutput() => AudioDeviceNative.GetDefaultOutput();

    public AudioDeviceState GetDeviceState(string deviceId) =>
        AudioDeviceNative.GetDeviceState(deviceId);

    public bool SetDefaultDevice(string deviceId, out int error) =>
        AudioDeviceNative.SetDefaultDevice(deviceId, out error);
}
