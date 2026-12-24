namespace ConsoleMode.Features.Display.Models;

public sealed class DisplayMonitorModel
{
    public ushort EdidManufactureId { get; set; }
    public ushort EdidProductCodeId { get; set; }
    public string DevicePath { get; set; } = string.Empty;
    public string FriendlyName { get; set; } = string.Empty;
    public uint OutputTechnology { get; set; }

    public bool? HdrSupported { get; set; }
    public bool? HdrEnabled { get; set; }
    public bool? HdrActive { get; set; }
    public bool? HdrLegacy { get; set; }
}
