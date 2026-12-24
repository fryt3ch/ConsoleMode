namespace ConsoleMode.Features.Display.Monitors;

internal sealed class MonitorTargetPlan
{
    public MonitorTargetPlan(MonitorConfigFile config, MonitorOption monitor, int x, int y, bool isPrimary)
    {
        Config = config;
        Monitor = monitor;
        X = x;
        Y = y;
        IsPrimary = isPrimary;
    }

    public MonitorConfigFile Config { get; }
    public MonitorOption Monitor { get; }
    public int X { get; set; }
    public int Y { get; set; }
    public bool IsPrimary { get; set; }
}
