namespace ConsoleMode.Features.Display.Models;

public sealed class MonitorConfigFile
{
    public DisplayMonitorModel Monitor { get; set; } = new();
    public uint Width { get; set; }
    public uint Height { get; set; }
    public uint RefreshHz { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public bool Primary { get; set; }
    public bool Enabled { get; set; } = true;
    public bool? HdrEnabled { get; set; }

    public MonitorConfigFile Clone() => new()
    {
        Monitor = new DisplayMonitorModel
        {
            EdidManufactureId = Monitor.EdidManufactureId,
            EdidProductCodeId = Monitor.EdidProductCodeId,
            DevicePath = Monitor.DevicePath,
            FriendlyName = Monitor.FriendlyName,
            OutputTechnology = Monitor.OutputTechnology,
            HdrSupported = Monitor.HdrSupported,
            HdrEnabled = Monitor.HdrEnabled,
            HdrActive = Monitor.HdrActive,
            HdrLegacy = Monitor.HdrLegacy,
        },
        Width = Width,
        Height = Height,
        RefreshHz = RefreshHz,
        X = X,
        Y = Y,
        Primary = Primary,
        Enabled = Enabled,
        HdrEnabled = HdrEnabled,
    };
}
