using ConsoleMode.Features.Display.Profiles;
using Xunit;

namespace ConsoleMode.Tests;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _directory;

    public ProfileStoreTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"ConsoleModeTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // best-effort cleanup
        }
    }

    private static MonitorProfileFile Draft(
        string name = "",
        bool enabled = true,
        string friendlyName = "TV") => new()
    {
        Name = name,
        Monitors =
        [
            new MonitorConfigFile
            {
                Monitor = new DisplayMonitorModel
                {
                    DevicePath = "\\\\?\\DISPLAY#TEST",
                    FriendlyName = friendlyName,
                },
                Width = 3840,
                Height = 2160,
                RefreshHz = 120,
                X = 100,
                Y = 50,
                Primary = true,
                Enabled = enabled,
                    HdrEnabled = true,
            },
        ],
    };

    [Fact]
    public void SaveReadDelete_RoundTripsProfileAndSnapshot()
    {
        var store = new ProfileStore(_directory);

        Assert.True(store.TrySave(null, "  Living Room  ", Draft(), out var savedId, out var error));
        Assert.Null(error);
        Assert.NotNull(savedId);
        Assert.True(store.Exists("Living Room"));
        Assert.True(store.Exists(savedId));
        Assert.Equal(savedId, store.ResolveId(" living room "));
        Assert.Equal("Living Room", store.GetDisplayName(savedId));

        Assert.True(store.TryGetMonitorProfile(savedId, out var loaded));
        Assert.NotNull(loaded);
        Assert.Equal("Living Room", loaded.Name);
        Assert.Single(loaded.Monitors);
        Assert.Equal(0, loaded.Monitors[0].X);
        Assert.Equal(0, loaded.Monitors[0].Y);
        Assert.True(loaded.Monitors[0].Primary);

        var snapshot = store.CaptureSnapshot();
        Assert.Contains("Living Room", snapshot.Names);
        Assert.Equal(savedId, snapshot.ResolveId("Living Room"));
        var item = Assert.Single(snapshot.GetItems());
        Assert.Equal(savedId, item.Id);
        Assert.NotEmpty(item.Summary);

        Assert.True(store.TryDelete(savedId, out error));
        Assert.Null(error);
        Assert.False(store.Exists(savedId));
        Assert.Empty(store.CaptureSnapshot().GetItems());
    }

    [Fact]
    public void TrySave_ValidatesNamesAndEnabledDisplays()
    {
        var store = new ProfileStore(_directory);

        Assert.False(store.TrySave(null, "", Draft(), out _, out var error));
        Assert.Equal("ProfileNameRequired", error);

        Assert.False(store.TrySave(null, "Desktop", Draft(), out _, out error));
        Assert.Equal("ProfileNameReserved", error);

        Assert.False(store.TrySave(null, "No Displays", Draft(enabled: false), out _, out error));
        Assert.Equal("NoEnabledDisplays", error);

        Assert.True(store.TrySave(null, "Gaming", Draft(), out var firstId, out error));
        Assert.Null(error);
        Assert.False(store.TrySave(null, "gaming", Draft(), out _, out error));
        Assert.Equal("ProfileExists", error);

        Assert.True(store.TrySave(firstId, "Gaming", Draft(), out var updatedId, out error));
        Assert.Null(error);
        Assert.Equal(firstId, updatedId);
    }

    [Fact]
    public void TryGetMonitorProfile_ReadsLegacyVersionTwoFile()
    {
        File.WriteAllText(
            Path.Combine(_directory, "legacy.json"),
            """
            {
              "version": 2,
              "name": "Legacy TV",
              "monitor": {
                "devicePath": "\\\\?\\DISPLAY#LEGACY",
                "friendlyName": "Legacy TV",
                "edidManufactureId": 1,
                "edidProductCodeId": 2,
                "outputTechnology": 5
              },
              "width": 1920,
              "height": 1080,
              "refreshHz": 60,
              "hdrEnabled": true
            }
            """);

        var store = new ProfileStore(_directory);

        Assert.True(store.TryGetMonitorProfile("Legacy TV", out var profile));
        Assert.NotNull(profile);
        var monitor = Assert.Single(profile.Monitors);
        Assert.Equal(1920u, monitor.Width);
        Assert.Equal(1080u, monitor.Height);
        Assert.Equal(60u, monitor.RefreshHz);
        Assert.True(monitor.Primary);
        Assert.True(monitor.Enabled);
        Assert.True(monitor.HdrEnabled);
    }

    [Fact]
    public void MigrateLegacyProfiles_ConvertsVersionOneAndBacksUpOriginal()
    {
        var legacyPath = Path.Combine(_directory, "old.json");
        File.WriteAllText(
            legacyPath,
            """
            {
              "version": 1,
              "name": "Old Profile",
              "paths": [
                {
                  "sourceAdapterLow": 1,
                  "sourceAdapterHigh": 0,
                  "sourceId": 2,
                  "sourceModeIndex": 0,
                  "sourceStatusFlags": 1,
                  "targetAdapterLow": 1,
                  "targetAdapterHigh": 0,
                  "targetId": 3,
                  "targetModeIndex": 1,
                  "outputTechnology": 5,
                  "refreshNumerator": 60,
                  "refreshDenominator": 1,
                  "targetAvailable": true,
                  "targetStatusFlags": 1,
                  "flags": 1
                }
              ],
              "modes": [
                {
                  "infoType": 1,
                  "id": 2,
                  "adapterLow": 1,
                  "adapterHigh": 0,
                  "source": { "width": 1920, "height": 1080, "pixelFormat": 4, "positionX": 0, "positionY": 0 }
                },
                {
                  "infoType": 2,
                  "id": 3,
                  "adapterLow": 1,
                  "adapterHigh": 0,
                  "target": {
                    "pixelRate": 0,
                    "hSyncNumerator": 0,
                    "hSyncDenominator": 0,
                    "vSyncNumerator": 60,
                    "vSyncDenominator": 1,
                    "activeWidth": 1920,
                    "activeHeight": 1080,
                    "totalWidth": 0,
                    "totalHeight": 0,
                    "videoStandard": 0,
                    "scanLineOrdering": 0
                  },
                  "monitor": {
                    "devicePath": "\\\\?\\DISPLAY#OLD",
                    "friendlyName": "Old TV",
                    "edidManufactureId": 1,
                    "edidProductCodeId": 2,
                    "outputTechnology": 5
                  }
                }
              ]
            }
            """);

        var store = new ProfileStore(_directory);

        Assert.Equal(1, store.MigrateLegacyProfiles());
        Assert.True(store.TryGetMonitorProfile("Old Profile", out var profile));
        Assert.NotNull(profile);
        var monitor = Assert.Single(profile.Monitors);
        Assert.Equal(1920u, monitor.Width);
        Assert.Equal(1080u, monitor.Height);
        Assert.Equal(60u, monitor.RefreshHz);
        Assert.True(File.Exists(Path.Combine(_directory, "legacy-backup", "old.json")));
    }
}
