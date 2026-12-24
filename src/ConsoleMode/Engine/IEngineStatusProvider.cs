namespace ConsoleMode.Engine;

public interface IEngineStatusProvider
{
    EngineState CurrentState { get; }

    event Action<EngineState>? StateChanged;
}
