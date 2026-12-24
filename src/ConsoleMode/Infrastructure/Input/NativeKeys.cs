using System.Runtime.InteropServices;

namespace ConsoleMode.Infrastructure;

public static class NativeKeys
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    public static bool IsWinHeld()
    {
        var left = GetAsyncKeyState(VkLWin);
        var right = GetAsyncKeyState(VkRWin);
        return ((left & 0x8000) != 0) || ((right & 0x8000) != 0);
    }
}
