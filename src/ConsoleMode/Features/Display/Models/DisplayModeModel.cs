namespace ConsoleMode.Features.Display.Models;

public sealed class DisplayModeModel
{
    public uint InfoType { get; set; }
    public uint Id { get; set; }
    public uint AdapterLow { get; set; }
    public uint AdapterHigh { get; set; }
    public DisplayTargetModeModel? Target { get; set; }
    public DisplaySourceModeModel? Source { get; set; }
    public DisplayMonitorModel? Monitor { get; set; }
}
