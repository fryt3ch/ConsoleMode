namespace ConsoleMode.Services;

public interface IEngineStatusProvider
{
    EngineState CurrentState { get; }

    event Action<EngineState>? StateChanged;
}
