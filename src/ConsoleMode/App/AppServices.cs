using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Profiles;

namespace ConsoleMode.Hosting;

internal sealed class AppServices
{
    public required AudioSessionService Audio { get; init; }
    public required ProfileStore Profiles { get; init; }
    public required LauncherRegistry Launchers { get; init; }
    public required SteamIntroService SteamIntro { get; init; }
}
