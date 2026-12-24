namespace ConsoleMode.Features.Launchers.Playnite;

public sealed record PlayniteCachedGames(IReadOnlyList<PlayniteGame> Games, DateTime UpdatedUtc);
