namespace ConsoleMode.Features.Display.Models;

public sealed class DisplayPathModel
{
    public uint SourceAdapterLow { get; set; }
    public uint SourceAdapterHigh { get; set; }
    public uint SourceId { get; set; }
    public uint SourceModeIndex { get; set; }
    public uint SourceStatusFlags { get; set; }

    public uint TargetAdapterLow { get; set; }
    public uint TargetAdapterHigh { get; set; }
    public uint TargetId { get; set; }
    public uint TargetModeIndex { get; set; }
    public uint OutputTechnology { get; set; }
    public uint Rotation { get; set; }
    public uint Scaling { get; set; }
    public uint RefreshNumerator { get; set; }
    public uint RefreshDenominator { get; set; }
    public uint ScanLineOrdering { get; set; }
    public bool TargetAvailable { get; set; }
    public uint TargetStatusFlags { get; set; }
    public uint Flags { get; set; }
}
