namespace ConsoleMode.Engine;

internal readonly record struct GameRuleTarget(string Key, string Profile);

internal sealed class RuleIndex
{
    private readonly Dictionary<string, string> _launcherRules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _processRules = new(StringComparer.OrdinalIgnoreCase);

    public void Update(IEnumerable<KeyValuePair<string, string>> rules)
    {
        _launcherRules.Clear();
        _processRules.Clear();

        foreach (var pair in rules)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            var key = pair.Key.Trim();
            if (key.Contains(':'))
            {
                _launcherRules[key] = pair.Value.Trim();
            }
            else
            {
                var name = key;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^4];
                }

                if (name.Length > 0)
                {
                    _processRules[name] = pair.Value.Trim();
                }
            }
        }
    }

    public GameRuleTarget? Resolve(string? launcherKey, Func<string, bool> isProcessRunning)
    {
        if (!string.IsNullOrWhiteSpace(launcherKey) &&
            _launcherRules.TryGetValue(launcherKey, out var launcherProfile))
        {
            return new GameRuleTarget(launcherKey, launcherProfile);
        }

        foreach (var pair in _processRules)
        {
            if (!isProcessRunning(pair.Key))
            {
                continue;
            }

            return new GameRuleTarget(pair.Key, pair.Value);
        }

        return null;
    }
}
