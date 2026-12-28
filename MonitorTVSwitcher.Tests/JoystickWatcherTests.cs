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
    public void UpdateChord_matches_button_plus_stick_direction_when_stick_is_slightly_off_axis()
    {
        var physical = new bool[32];
        physical[0] = true; // A
        var buttons = GamepadButtons.FromAxes(
            GamepadButtons.Axes.X | GamepadButtons.Axes.Y,
            60000,
            55000,
            GamepadButtons.AxisCenter,
            GamepadButtons.AxisCenter,
            GamepadButtons.AxisCenter,
            physical);
        var state = new JoystickWatcher.ChordWatchState();

        Assert.True(JoystickWatcher.UpdateChord(
            [0, GamepadButtons.LeftStickRight],
            buttons,
            hasStrictSuperset: false,
            state));
    }

    [Fact]
    public void UpdateChord_matches_opposite_triggers_when_separate_trigger_values_are_available()
    {
        var previous = new bool[GamepadButtons.TotalButtonCount];
        var buttons = new bool[GamepadButtons.TotalButtonCount];
        GamepadButtons.ApplySeparateTriggers(buttons, previous, 255, 255);
        var state = new JoystickWatcher.ChordWatchState();

        Assert.True(JoystickWatcher.UpdateChord(
            [GamepadButtons.LeftTrigger, GamepadButtons.RightTrigger],
            buttons,
            hasStrictSuperset: false,
            state));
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

    private static bool[] FullButtons(params int[] pressed)
    {
        var buttons = new bool[GamepadButtons.TotalButtonCount];
        foreach (int index in pressed)
        {
            buttons[index] = true;
        }

        return buttons;
    }

    [Fact]
    public void AltTab_close_ignores_analog_stick_movement()
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();
        bool[] idle = FullButtons();
        bool[] stickRight = FullButtons(GamepadButtons.LeftStickRight);

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(idle, idle), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(stickRight, idle), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(FullButtons(GamepadButtons.LeftStickDown), stickRight), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(idle, FullButtons(GamepadButtons.LeftStickDown)), state));

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(FullButtons(5), idle), state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(One(idle, FullButtons(5)), state));
    }

    [Fact]
    public void AltTab_close_waits_for_physical_button_even_if_stick_is_released_first()
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();
        bool[] idle = FullButtons();
        bool[] stick = FullButtons(GamepadButtons.LeftStickRight);

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(idle, idle), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(stick, idle), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(FullButtons(GamepadButtons.LeftStickRight, 5), stick), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(FullButtons(5), FullButtons(GamepadButtons.LeftStickRight, 5)), state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(One(idle, FullButtons(5)), state));
    }

    private static IReadOnlyList<(Guid Device, bool[] Pressed, bool[]? Previous)> One(
        bool[] pressed,
        bool[]? previous = null,
        Guid? device = null)
    {
        return [(device ?? Guid.Empty, pressed, previous)];
    }

    [Fact]
    public void AltTab_close_waits_for_new_press_then_release()
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();
        bool[] held = Buttons(2, 3);

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(held, Buttons()), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(held, held), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(Buttons(), held), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(Buttons(5), Buttons()), state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(One(Buttons(), Buttons(5)), state));
    }

    [Fact]
    public void AltTab_close_ignores_initial_held_buttons()
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();
        bool[] held = Buttons(0, 1);

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(held, Buttons()), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(held, held), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(Buttons(), held), state));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    public void AltTab_close_handles_any_button(int index)
    {
        var state = new JoystickWatcher.AltTabCloseWatchState();

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(Buttons(), Buttons()), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(One(Buttons(index), Buttons()), state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(One(Buttons(), Buttons(index)), state));
    }

    [Fact]
    public void AltTab_close_tracks_pending_device_across_multiple_controllers()
    {
        Guid a = Guid.NewGuid();
        Guid b = Guid.NewGuid();
        bool[] opener = Buttons(2, 3);
        bool[] idle = Buttons();
        var state = new JoystickWatcher.AltTabCloseWatchState();

        Assert.False(JoystickWatcher.UpdateAltTabClose(
            [(a, opener, idle), (b, idle, idle)], state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(
            [(a, opener, opener), (b, idle, idle)], state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(
            [(a, idle, opener), (b, idle, idle)], state));

        Assert.False(JoystickWatcher.UpdateAltTabClose(
            [(a, Buttons(5), idle), (b, idle, idle)], state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(
            [(a, Buttons(5), Buttons(5)), (b, idle, idle)], state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(
            [(a, idle, Buttons(5)), (b, idle, idle)], state));
    }

    [Fact]
    public void AltTab_close_requests_close_if_pending_device_disappears()
    {
        Guid a = Guid.NewGuid();
        Guid b = Guid.NewGuid();
        var state = new JoystickWatcher.AltTabCloseWatchState();

        Assert.False(JoystickWatcher.UpdateAltTabClose(One(Buttons(), Buttons(), a), state));
        Assert.False(JoystickWatcher.UpdateAltTabClose(
            [(a, Buttons(5), Buttons()), (b, Buttons(), Buttons())], state));
        Assert.True(JoystickWatcher.UpdateAltTabClose(
            [(b, Buttons(), Buttons())], state));
    }
}
