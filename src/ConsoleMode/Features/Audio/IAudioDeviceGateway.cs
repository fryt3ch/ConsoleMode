namespace ConsoleMode.Features.Audio;

internal interface IAudioDeviceGateway
{
    IReadOnlyList<AudioDeviceInfo> EnumerateRenderDevices();
    AudioEndpointRef? GetDefaultOutput();
    AudioDeviceState GetDeviceState(string deviceId);
    bool SetDefaultDevice(string deviceId, out int error);
}
