namespace ConsoleMode.Core;

public enum EngineMode
{
    Desktop,
    Console,
}

public sealed record EngineState(
    bool MonitoringEnabled,
    EngineMode Mode,
    string? GameProfile,
    string? GameKey)
{
    public bool IsConsole => Mode == EngineMode.Console;
}
