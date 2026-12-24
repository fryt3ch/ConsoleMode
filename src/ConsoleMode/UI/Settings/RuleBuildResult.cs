namespace ConsoleMode.UI.Settings;

internal sealed record RuleBuildResult(
    IReadOnlyList<GameRuleItem> Items,
    IReadOnlyDictionary<string, string> NormalizedRules);
