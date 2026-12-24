namespace ConsoleMode.Core;

public sealed record EngineState(
    bool MonitoringEnabled,
    EngineMode Mode,
    string? GameProfile,
    string? GameKey)
{
    public bool IsConsole => Mode == EngineMode.Console;
}
