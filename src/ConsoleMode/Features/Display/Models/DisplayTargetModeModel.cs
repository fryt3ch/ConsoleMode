namespace ConsoleMode.Features.Display.Models;

public sealed class DisplayTargetModeModel
{
    public ulong PixelRate { get; set; }
    public uint HSyncNumerator { get; set; }
    public uint HSyncDenominator { get; set; }
    public uint VSyncNumerator { get; set; }
    public uint VSyncDenominator { get; set; }
    public uint ActiveWidth { get; set; }
    public uint ActiveHeight { get; set; }
    public uint TotalWidth { get; set; }
    public uint TotalHeight { get; set; }
    public uint VideoStandard { get; set; }
    public uint ScanLineOrdering { get; set; }
}
