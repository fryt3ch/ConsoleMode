using System.Runtime.InteropServices;

namespace ConsoleMode.Infrastructure;

[StructLayout(LayoutKind.Sequential)]
public struct XINPUT_STATE
{
    public uint dwPacketNumber;
    public XINPUT_GAMEPAD Gamepad;
}
