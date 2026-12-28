using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class ShortcutSettingsTests
{
    private const string DisplayPath = @"\\?\DISPLAY#TEST";

    [Fact]
    public void HasBinding_reports_configured_and_empty_bindings()
    {
        var settings = new AppSettings
        {
            MouseButtons = [2, 3],
            AltTabButtons = [4],
            MouseLeftButton = 0,
            MouseRightButton = -1,
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = DisplayPath,
                    DisplayName = "TV",
                    Buttons = [5, 6]
                }
            ]
        };

        Assert.True(ShortcutSettings.HasBinding(settings, RecordTarget.Mouse));
        Assert.True(ShortcutSettings.HasBinding(settings, RecordTarget.AltTab));
        Assert.True(ShortcutSettings.HasBinding(settings, RecordTarget.LeftClick));
        Assert.False(ShortcutSettings.HasBinding(settings, RecordTarget.RightClick));
        Assert.True(ShortcutSettings.HasBinding(settings, RecordTarget.DisplaySwitch, DisplayPath));

        ShortcutSettings.Clear(settings, RecordTarget.Mouse);
        ShortcutSettings.Clear(settings, RecordTarget.AltTab);
        ShortcutSettings.Clear(settings, RecordTarget.LeftClick);
        ShortcutSettings.Clear(settings, RecordTarget.DisplaySwitch, DisplayPath);

        Assert.False(ShortcutSettings.HasBinding(settings, RecordTarget.Mouse));
        Assert.False(ShortcutSettings.HasBinding(settings, RecordTarget.AltTab));
        Assert.False(ShortcutSettings.HasBinding(settings, RecordTarget.LeftClick));
        Assert.False(ShortcutSettings.HasBinding(settings, RecordTarget.DisplaySwitch, DisplayPath));
    }

    [Fact]
    public void Clear_mouse_empties_buttons_and_removes_conflict()
    {
        var settings = new AppSettings
        {
            MouseTriggerKind = TriggerKind.Chord,
            MouseButtons = [2, 3]
        };

        Assert.Equal("Mouse control", ShortcutRules.FindConflict(settings, TriggerKind.Chord, [3, 2]));

        ShortcutSettings.Clear(settings, RecordTarget.Mouse);

        Assert.Empty(settings.MouseButtons);
        Assert.Null(ShortcutRules.FindConflict(settings, TriggerKind.Chord, [3, 2]));
    }

    [Fact]
    public void Clear_alt_tab_empties_buttons_and_removes_conflict()
    {
        var settings = new AppSettings
        {
            AltTabTriggerKind = TriggerKind.Chord,
            AltTabButtons = [4, 5]
        };

        Assert.Equal("Alt+Tab", ShortcutRules.FindConflict(settings, TriggerKind.Chord, [5, 4]));

        ShortcutSettings.Clear(settings, RecordTarget.AltTab);

        Assert.Empty(settings.AltTabButtons);
        Assert.NotEqual("Alt+Tab", ShortcutRules.FindConflict(settings, TriggerKind.Chord, [5, 4]));
    }

    [Fact]
    public void Clear_display_preserves_trigger_kind_and_drops_shortcut()
    {
        var settings = new AppSettings
        {
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = DisplayPath,
                    DisplayName = "TV",
                    TriggerKind = TriggerKind.Sequence,
                    Buttons = [2, 3]
                }
            ]
        };

        ShortcutSettings.Clear(settings, RecordTarget.DisplaySwitch, DisplayPath);

        Assert.Equal(TriggerKind.Sequence, settings.Displays[0].TriggerKind);
        Assert.Empty(settings.Displays[0].Buttons);
        Assert.Empty(ShortcutRules.GetSwitchShortcuts(settings));
    }

    [Fact]
    public void Clear_clicks_sets_negative_and_keeps_other_click()
    {
        var settings = new AppSettings
        {
            MouseLeftButton = 0,
            MouseRightButton = 1
        };

        ShortcutSettings.Clear(settings, RecordTarget.LeftClick);

        Assert.Equal(-1, settings.MouseLeftButton);
        Assert.Equal(1, settings.MouseRightButton);

        ShortcutSettings.Clear(settings, RecordTarget.RightClick);

        Assert.Equal(-1, settings.MouseLeftButton);
        Assert.Equal(-1, settings.MouseRightButton);
    }

    [Fact]
    public void Clear_display_with_unknown_path_does_nothing()
    {
        var settings = new AppSettings();

        ShortcutSettings.Clear(settings, RecordTarget.DisplaySwitch, DisplayPath);

        Assert.Empty(settings.Displays);
    }
}
