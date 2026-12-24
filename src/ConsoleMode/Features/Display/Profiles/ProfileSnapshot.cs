using ConsoleMode.Localization;

namespace ConsoleMode.Features.Display.Profiles;

internal sealed record ProfileSnapshotEntry(string Id, string Name, string Summary);

public sealed class ProfileSnapshot
{
    private readonly IReadOnlyDictionary<string, ProfileSnapshotEntry> _byId;
    private readonly IReadOnlyDictionary<string, string> _nameToId;

    internal ProfileSnapshot(
        IReadOnlyDictionary<string, ProfileSnapshotEntry> byId,
        IReadOnlyDictionary<string, string> nameToId)
    {
        _byId = byId;
        _nameToId = nameToId;
        Names = _byId.Values
            .Where(entry => !string.Equals(entry.Id, ProfileStore.DesktopProfileId, StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.Name)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<string> Names { get; }

    public string? ResolveId(string? reference)
    {
        return TryResolve(reference, out var entry) ? entry.Id : null;
    }

    public string? GetDisplayName(string? reference)
    {
        if (TryResolve(reference, out var entry))
        {
            return entry.Name;
        }

        return string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
    }

    public string GetSummary(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return string.Empty;
        }

        if (TryResolve(reference, out var entry))
        {
            return entry.Summary;
        }

        return Localizer.Format("ProfileNotFound", reference.Trim());
    }

    public IReadOnlyList<ProfileListItem> GetItems()
    {
        return _byId.Values
            .Where(entry => !string.Equals(entry.Id, ProfileStore.DesktopProfileId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new ProfileListItem(entry.Id, entry.Name, entry.Summary))
            .ToList();
    }

    private bool TryResolve(string? reference, out ProfileSnapshotEntry entry)
    {
        entry = null!;

        if (string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }

        var value = reference.Trim();

        if (_byId.TryGetValue(value, out entry!))
        {
            return true;
        }

        if (_nameToId.TryGetValue(value, out var id) &&
            _byId.TryGetValue(id, out entry!))
        {
            return true;
        }

        return false;
    }
}
