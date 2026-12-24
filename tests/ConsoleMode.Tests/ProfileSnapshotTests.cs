using ConsoleMode.Features.Display.Profiles;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class ProfileSnapshotTests
{
    private static ProfileSnapshot CreateSnapshot()
    {
        var entries = new Dictionary<string, ProfileSnapshotEntry>(StringComparer.OrdinalIgnoreCase)
        {
            ["id1"] = new("id1", "Gaming", "summary-1"),
            ["id2"] = new("id2", "Work", "summary-2"),
            [ProfileStore.DesktopProfileId] = new(ProfileStore.DesktopProfileId, "Desktop", "desktop-summary"),
        };
        var nameToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Gaming"] = "id1",
            ["Work"] = "id2",
            ["Desktop"] = ProfileStore.DesktopProfileId,
        };

        return new ProfileSnapshot(entries, nameToId);
    }

    [Fact]
    public void Names_ExcludesDesktopAndSortsCaseInsensitively()
    {
        var snapshot = CreateSnapshot();

        Assert.Equal(["Gaming", "Work"], snapshot.Names);
    }

    [Fact]
    public void GetItems_ExcludesDesktopAndProjectsItems()
    {
        var snapshot = CreateSnapshot();

        var items = snapshot.GetItems();

        Assert.Equal(2, items.Count);
        Assert.Equal("Gaming", items[0].Name);
        Assert.Equal("summary-1", items[0].Summary);
        Assert.Equal("Work", items[1].Name);
        Assert.DoesNotContain(items, item => item.Id == ProfileStore.DesktopProfileId);
    }

    [Fact]
    public void ResolveId_ResolvesByIdAndNameCaseInsensitively()
    {
        var snapshot = CreateSnapshot();

        Assert.Equal("id1", snapshot.ResolveId("ID1"));
        Assert.Equal("id1", snapshot.ResolveId("  gaming "));
        Assert.Null(snapshot.ResolveId("missing"));
        Assert.Null(snapshot.ResolveId(" "));
    }

    [Fact]
    public void DisplayNameAndSummary_HandleKnownAndMissingReferences()
    {
        var snapshot = CreateSnapshot();

        Assert.Equal("Gaming", snapshot.GetDisplayName("id1"));
        Assert.Equal("missing", snapshot.GetDisplayName(" missing "));
        Assert.Null(snapshot.GetDisplayName(null));
        Assert.Equal("summary-1", snapshot.GetSummary("Gaming"));
        Assert.Contains("missing", snapshot.GetSummary("missing"));
        Assert.Equal(string.Empty, snapshot.GetSummary(null));
    }
}
