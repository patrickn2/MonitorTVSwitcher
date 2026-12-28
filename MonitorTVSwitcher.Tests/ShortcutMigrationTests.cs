using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Native;
using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class ShortcutMigrationTests
{
    [Fact]
    public void TryMigrateLegacy_moves_v11_shortcut_to_first_tv_and_clears_legacy()
    {
        var settings = new AppSettings
        {
            TriggerKind = TriggerKind.Sequence,
            Buttons = [4, 5, 6]
        };
        var displays = new[]
        {
            Display("M", "Dell Monitor"),
            Display("A", "Living Room TV"),
            Display("B", "Bedroom TV")
        };

        bool changed = ShortcutMigration.TryMigrateLegacy(settings, displays);

        Assert.True(changed);
        var living = Assert.Single(settings.Displays, d => d.DevicePath == "A");
        Assert.Equal(TriggerKind.Sequence, living.TriggerKind);
        Assert.Equal([4, 5, 6], living.Buttons);
        Assert.Equal("Living Room TV", living.DisplayName);
        Assert.DoesNotContain(settings.Displays, d => d.DevicePath == "B" && d.Buttons.Count > 0);
        Assert.Empty(settings.Buttons);
        Assert.Equal(TriggerKind.Chord, settings.TriggerKind);
    }

    [Fact]
    public void TryMigrateLegacy_returns_false_and_keeps_legacy_when_no_tv_connected()
    {
        var settings = new AppSettings
        {
            TriggerKind = TriggerKind.Sequence,
            Buttons = [4, 5]
        };
        var displays = new[] { Display("M", "Dell Monitor") };

        bool changed = ShortcutMigration.TryMigrateLegacy(settings, displays);

        Assert.False(changed);
        Assert.Equal(TriggerKind.Sequence, settings.TriggerKind);
        Assert.Equal([4, 5], settings.Buttons);
        Assert.Empty(settings.Displays);
    }

    [Fact]
    public void TryMigrateLegacy_clears_legacy_when_tv_already_has_shortcut()
    {
        var settings = new AppSettings
        {
            TriggerKind = TriggerKind.Sequence,
            Buttons = [4, 5]
        };
        settings.Displays.Add(new DisplayOverride
        {
            DevicePath = "A",
            Role = DisplayRole.Tv,
            TriggerKind = TriggerKind.Chord,
            Buttons = [8, 9],
            DisplayName = "Configured TV"
        });
        var displays = new[] { Display("A", "Living Room TV") };

        bool changed = ShortcutMigration.TryMigrateLegacy(settings, displays);

        Assert.True(changed);
        var tv = Assert.Single(settings.Displays);
        Assert.Equal(TriggerKind.Chord, tv.TriggerKind);
        Assert.Equal([8, 9], tv.Buttons);
        Assert.Equal("Configured TV", tv.DisplayName);
        Assert.Empty(settings.Buttons);
        Assert.Equal(TriggerKind.Chord, settings.TriggerKind);
    }

    private static DisplayInfo Display(string path, string name) => new()
    {
        AdapterId = default,
        TargetId = 0,
        SourceId = 0,
        DevicePath = path,
        FriendlyName = name,
        GdiDeviceName = name,
        OutputTechnology = OutputTechnology.Hdmi,
        IsActive = false,
        IsPrimary = false,
        IsAvailable = true
    };
}
