using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class JoystickWatcherTests
{
    private static bool[] Buttons(params int[] pressed)
    {
        var buttons = new bool[32];
        foreach (int index in pressed)
        {
            buttons[index] = true;
        }

        return buttons;
    }

    [Fact]
    public void IsChordPressed_matches_exact_combination_regardless_of_order_or_duplicates()
    {
        Assert.True(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5, 6)));
        Assert.True(JoystickWatcher.IsChordPressed([5, 5, 6, 4], Buttons(4, 5, 6)));
    }

    [Fact]
    public void IsChordPressed_rejects_extra_buttons()
    {
        Assert.False(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5, 6, 7)));
    }

    [Fact]
    public void IsChordPressed_rejects_missing_buttons()
    {
        Assert.False(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5)));
        Assert.False(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5, 7)));
    }

    [Fact]
    public void IsChordPressed_rejects_empty_bindings()
    {
        Assert.False(JoystickWatcher.IsChordPressed([], Buttons()));
        Assert.False(JoystickWatcher.IsChordPressed([], Buttons(4)));
    }

    [Fact]
    public void UpdateChord_without_superset_triggers_immediately_and_rearms_after_release()
    {
        var state = new JoystickWatcher.ChordWatchState();

        Assert.True(JoystickWatcher.UpdateChord([4, 5], Buttons(4, 5), hasStrictSuperset: false, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5], Buttons(4, 5), hasStrictSuperset: false, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5], Buttons(), hasStrictSuperset: false, state));
        Assert.True(JoystickWatcher.UpdateChord([4, 5], Buttons(4, 5), hasStrictSuperset: false, state));
    }

    [Fact]
    public void UpdateChord_subset_waits_for_release_when_superset_exists()
    {
        var state = new JoystickWatcher.ChordWatchState();

        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6), hasStrictSuperset: true, state));
        Assert.True(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5), hasStrictSuperset: true, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(), hasStrictSuperset: true, state));
    }

    [Fact]
    public void UpdateChord_subset_does_not_fire_when_superset_chord_is_pressed_and_released()
    {
        var mouse = new JoystickWatcher.ChordWatchState();
        var tv = new JoystickWatcher.ChordWatchState();

        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6), hasStrictSuperset: true, mouse));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6, 7), hasStrictSuperset: true, mouse));
        Assert.True(JoystickWatcher.UpdateChord([4, 5, 6, 7], Buttons(4, 5, 6, 7), hasStrictSuperset: false, tv));

        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6), hasStrictSuperset: true, mouse));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(), hasStrictSuperset: true, mouse));
    }

    [Fact]
    public void UpdateChord_subset_stays_blocked_then_rearms_after_all_buttons_release()
    {
        var state = new JoystickWatcher.ChordWatchState();

        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6), hasStrictSuperset: true, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6, 7), hasStrictSuperset: true, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6), hasStrictSuperset: true, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5), hasStrictSuperset: true, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(), hasStrictSuperset: true, state));
        Assert.False(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5, 6), hasStrictSuperset: true, state));
        Assert.True(JoystickWatcher.UpdateChord([4, 5, 6], Buttons(4, 5), hasStrictSuperset: true, state));
    }

    [Fact]
    public void AltTab_close_waits_for_new_press_then_release()
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();
        bool[] held = Buttons(2, 3);

        Assert.False(JoystickWatcher.UpdateAltTabClose(held, Buttons(), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(held, held, state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(Buttons(), held, state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(Buttons(5), Buttons(), state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(Buttons(), Buttons(5), state));
    }

    [Fact]
    public void AltTab_close_ignores_initial_held_buttons()
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();
        bool[] held = Buttons(0, 1);

        Assert.False(JoystickWatcher.UpdateAltTabClose(held, Buttons(), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(held, held, state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(Buttons(), held, state));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    public void AltTab_close_handles_any_button(int index)
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();

        Assert.False(JoystickWatcher.UpdateAltTabClose(Buttons(), Buttons(), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(Buttons(index), Buttons(), state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(Buttons(), Buttons(index), state));
    }
}
