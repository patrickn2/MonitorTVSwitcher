using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class ShortcutRulesTests
{
    [Fact]
    public void AreEquivalent_chord_ignores_order()
    {
        Assert.True(ShortcutRules.AreEquivalent(TriggerKind.Chord, [4, 5], TriggerKind.Chord, [5, 4]));
    }

    [Fact]
    public void AreEquivalent_sequences_respect_order()
    {
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Sequence, [4, 5], TriggerKind.Sequence, [5, 4]));
        Assert.True(ShortcutRules.AreEquivalent(TriggerKind.Sequence, [4, 5], TriggerKind.Sequence, [4, 5]));
    }

    [Fact]
    public void AreEquivalent_one_button_chord_and_sequence_conflict()
    {
        Assert.True(ShortcutRules.AreEquivalent(TriggerKind.Chord, [4], TriggerKind.Sequence, [4]));
        Assert.True(ShortcutRules.AreEquivalent(TriggerKind.Sequence, [4], TriggerKind.Chord, [4]));
    }

    [Fact]
    public void AreEquivalent_multi_button_chord_and_sequence_do_not_conflict()
    {
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Chord, [4, 5], TriggerKind.Sequence, [4, 5]));
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Chord, [4, 5], TriggerKind.Sequence, [5, 4]));
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Chord, [6, 4, 5], TriggerKind.Sequence, [6, 4, 4, 5, 4, 4]));
    }

    [Fact]
    public void AreEquivalent_returns_false_for_empty_bindings()
    {
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Chord, [], TriggerKind.Chord, []));
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Chord, [], TriggerKind.Chord, [4]));
        Assert.False(ShortcutRules.AreEquivalent(TriggerKind.Sequence, [4], TriggerKind.Sequence, []));
    }

    [Fact]
    public void FindConflict_finds_other_tv_shortcut_by_label()
    {
        var settings = new AppSettings
        {
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [4, 5]
                },
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#B",
                    DisplayName = "Bedroom TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [6, 7]
                }
            ]
        };

        string? conflict = ShortcutRules.FindConflict(
            settings,
            TriggerKind.Chord,
            [5, 4],
            excludeDisplayPath: @"\\?\DISPLAY#B");

        Assert.Equal("Living Room TV", conflict);
    }

    [Fact]
    public void FindConflict_finds_mouse_shortcut_as_Mouse_control()
    {
        var settings = new AppSettings
        {
            MouseTriggerKind = TriggerKind.Chord,
            MouseButtons = [2, 3],
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [4, 5]
                }
            ]
        };

        string? conflict = ShortcutRules.FindConflict(
            settings,
            TriggerKind.Chord,
            [3, 2],
            excludeDisplayPath: @"\\?\DISPLAY#A");

        Assert.Equal("Mouse control", conflict);
    }

    [Fact]
    public void FindConflict_allows_mouse_chord_matching_tv_sequence_button_set()
    {
        var settings = new AppSettings
        {
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Sequence,
                    Buttons = [6, 4, 4, 5, 4, 4]
                }
            ]
        };

        Assert.Null(ShortcutRules.FindConflict(
            settings,
            TriggerKind.Chord,
            [4, 5, 6],
            excludeDisplayPath: null,
            excludeMouse: true));
    }

    [Fact]
    public void FindConflict_skips_excluded_display_and_ignores_self()
    {
        var settings = new AppSettings
        {
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [4, 5]
                }
            ]
        };

        Assert.Null(ShortcutRules.FindConflict(
            settings,
            TriggerKind.Chord,
            [5, 4],
            excludeDisplayPath: @"\\?\DISPLAY#A"));
    }

    [Fact]
    public void GetSwitchShortcuts_ignores_empty_bindings_and_uses_display_name()
    {
        var settings = new AppSettings
        {
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Sequence,
                    Buttons = [4, 5]
                },
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#B",
                    DisplayName = "Bedroom TV",
                    Buttons = []
                },
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#C",
                    Buttons = [8]
                }
            ]
        };

        var shortcuts = ShortcutRules.GetSwitchShortcuts(settings);

        Assert.Equal(2, shortcuts.Count);
        var living = Assert.Single(shortcuts, s => s.DevicePath == @"\\?\DISPLAY#A");
        Assert.Equal("Living Room TV", living.Label);
        Assert.Equal(TriggerKind.Sequence, living.Kind);
        Assert.Equal([4, 5], living.Buttons);
        Assert.Null(living.ConflictWith);
        Assert.Equal("TV", Assert.Single(shortcuts, s => s.DevicePath == @"\\?\DISPLAY#C").Label);
    }

    [Fact]
    public void GetSwitchShortcuts_flags_both_duplicate_tvs()
    {
        var settings = new AppSettings
        {
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [4, 5]
                },
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#B",
                    DisplayName = "Bedroom TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [5, 4]
                }
            ]
        };

        var shortcuts = ShortcutRules.GetSwitchShortcuts(settings);

        Assert.Equal("Bedroom TV", Assert.Single(shortcuts, s => s.DevicePath == @"\\?\DISPLAY#A").ConflictWith);
        Assert.Equal("Living Room TV", Assert.Single(shortcuts, s => s.DevicePath == @"\\?\DISPLAY#B").ConflictWith);
    }

    [Fact]
    public void GetSwitchShortcuts_flags_tv_conflicting_with_mouse_shortcut()
    {
        var settings = new AppSettings
        {
            MouseTriggerKind = TriggerKind.Sequence,
            MouseButtons = [4, 5],
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Sequence,
                    Buttons = [4, 5]
                }
            ]
        };

        var shortcut = Assert.Single(ShortcutRules.GetSwitchShortcuts(settings));

        Assert.Equal("Mouse control", shortcut.ConflictWith);
    }

    [Fact]
    public void HasStrictSupersetChord_detects_longer_chord_from_mouse_or_tv()
    {
        var settings = new AppSettings
        {
            MouseTriggerKind = TriggerKind.Chord,
            MouseButtons = [4, 5, 6],
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [4, 5, 6, 7]
                }
            ]
        };

        Assert.True(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Chord, [4, 5, 6]));
        Assert.False(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Chord, [4, 5, 6, 7]));
    }

    [Fact]
    public void HasStrictSupersetChord_ignores_non_chords_and_equal_chords()
    {
        var settings = new AppSettings
        {
            MouseTriggerKind = TriggerKind.Chord,
            MouseButtons = [4, 5, 6],
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Sequence,
                    Buttons = [4, 5, 6, 7]
                },
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#B",
                    DisplayName = "Bedroom TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [4, 5]
                }
            ]
        };

        Assert.False(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Sequence, [4, 5, 6, 7]));
        Assert.False(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Chord, [6, 5, 4]));
        Assert.True(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Chord, [4, 5]));
    }

    [Fact]
    public void FindConflict_finds_alt_tab_shortcut_as_Alt_Tab()
    {
        var settings = new AppSettings
        {
            AltTabTriggerKind = TriggerKind.Chord,
            AltTabButtons = [2, 3]
        };

        Assert.Equal(
            "Alt+Tab",
            ShortcutRules.FindConflict(settings, TriggerKind.Chord, [3, 2]));
        Assert.Null(ShortcutRules.FindConflict(
            settings,
            TriggerKind.Chord,
            [3, 2],
            excludeAltTab: true));
    }

    [Fact]
    public void GetSwitchShortcuts_flags_tv_conflicting_with_alt_tab_shortcut()
    {
        var settings = new AppSettings
        {
            AltTabTriggerKind = TriggerKind.Chord,
            AltTabButtons = [2, 3],
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Chord,
                    Buttons = [3, 2]
                }
            ]
        };

        var shortcut = Assert.Single(ShortcutRules.GetSwitchShortcuts(settings));

        Assert.Equal("Alt+Tab", shortcut.ConflictWith);
    }

    [Fact]
    public void HasStrictSupersetChord_detects_longer_chord_from_alt_tab()
    {
        var settings = new AppSettings
        {
            AltTabTriggerKind = TriggerKind.Chord,
            AltTabButtons = [4, 5, 6]
        };

        Assert.True(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Chord, [4, 5]));
        Assert.False(ShortcutRules.HasStrictSupersetChord(settings, TriggerKind.Chord, [4, 5, 6]));
    }

    [Fact]
    public void GetSwitchShortcuts_does_not_flag_tv_sequence_against_mouse_chord_with_same_set()
    {
        var settings = new AppSettings
        {
            MouseTriggerKind = TriggerKind.Chord,
            MouseButtons = [4, 5, 6],
            Displays =
            [
                new DisplayOverride
                {
                    DevicePath = @"\\?\DISPLAY#A",
                    DisplayName = "Living Room TV",
                    TriggerKind = TriggerKind.Sequence,
                    Buttons = [6, 4, 4, 5, 4, 4]
                }
            ]
        };

        var shortcut = Assert.Single(ShortcutRules.GetSwitchShortcuts(settings));

        Assert.Null(shortcut.ConflictWith);
    }
}
