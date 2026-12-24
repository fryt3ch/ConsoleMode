using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Localization;

namespace ConsoleMode.UI.Settings;

internal sealed record RuleBuildResult(
    IReadOnlyList<GameRuleItem> Items,
    IReadOnlyDictionary<string, string> NormalizedRules);

internal static class RuleListItemBuilder
{
    public static RuleBuildResult Build(
        IReadOnlyDictionary<string, string> rules,
        ProfileSnapshot snapshot,
        Func<string, string?> resolveGameName)
    {
        var normalized = new Dictionary<string, string>(rules.Count, StringComparer.OrdinalIgnoreCase);
        var items = new List<GameRuleItem>(rules.Count);

        foreach (var pair in rules)
        {
            var profileId = snapshot.ResolveId(pair.Value) ?? pair.Value;
            normalized[pair.Key] = profileId;
            var gameName = resolveGameName(pair.Key);
            if (string.IsNullOrWhiteSpace(gameName))
            {
                gameName = pair.Key.Contains(':')
                    ? pair.Key
                    : Localizer.Format("ProcessSuffix", pair.Key);
            }

            items.Add(new GameRuleItem(
                pair.Key,
                gameName,
                snapshot.GetDisplayName(profileId) ?? profileId,
                snapshot.GetSummary(profileId)));
        }

        return new RuleBuildResult(items, normalized);
    }
}
