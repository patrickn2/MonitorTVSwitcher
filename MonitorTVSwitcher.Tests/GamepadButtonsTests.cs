using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class GamepadButtonsTests
{
    private const int Center = GamepadButtons.AxisCenter;
    private const int Min = 0;
    private const int Max = 65535;

    private static bool Pressed(bool[] buttons, int index) => buttons[index];

    [Fact]
    public void FromAxes_centered_axes_have_no_virtual_buttons_pressed()
    {
        var buttons = GamepadButtons.FromAxes(
            GamepadButtons.Axes.X | GamepadButtons.Axes.Y | GamepadButtons.Axes.Z
                | GamepadButtons.Axes.RotationX | GamepadButtons.Axes.RotationY,
            Center, Center, Center, Center, Center);

        Assert.DoesNotContain(true, buttons);
    }

    [Fact]
    public void FromAxes_z_axis_high_is_left_trigger_and_low_is_right_trigger()
    {
        var axes = GamepadButtons.Axes.Z;

        var left = GamepadButtons.FromAxes(axes, Center, Center, Max, Center, Center);
        Assert.True(Pressed(left, GamepadButtons.LeftTrigger));
        Assert.False(Pressed(left, GamepadButtons.RightTrigger));

        var right = GamepadButtons.FromAxes(axes, Center, Center, Min, Center, Center);
        Assert.False(Pressed(right, GamepadButtons.LeftTrigger));
        Assert.True(Pressed(right, GamepadButtons.RightTrigger));
    }

    [Fact]
    public void FromAxes_left_stick_directions_become_digital_buttons()
    {
        var axes = GamepadButtons.Axes.X | GamepadButtons.Axes.Y;

        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Min, Center, Center, Center, Center), GamepadButtons.LeftStickLeft));
        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Max, Center, Center, Center, Center), GamepadButtons.LeftStickRight));
        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Center, Min, Center, Center, Center), GamepadButtons.LeftStickUp));
        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Center, Max, Center, Center, Center), GamepadButtons.LeftStickDown));
    }

    [Fact]
    public void FromAxes_right_stick_directions_become_digital_buttons()
    {
        var axes = GamepadButtons.Axes.RotationX | GamepadButtons.Axes.RotationY;

        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Center, Center, Center, Min, Center), GamepadButtons.RightStickLeft));
        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Center, Center, Center, Max, Center), GamepadButtons.RightStickRight));
        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Center, Center, Center, Center, Min), GamepadButtons.RightStickUp));
        Assert.True(Pressed(GamepadButtons.FromAxes(axes, Center, Center, Center, Center, Max), GamepadButtons.RightStickDown));
    }

    [Fact]
    public void FromAxes_diagonal_stick_presses_only_dominant_direction()
    {
        var axes = GamepadButtons.Axes.X | GamepadButtons.Axes.Y;
        int low = Center + (int)(GamepadButtons.AxisHalfRange * 0.8);

        var horizontally = GamepadButtons.FromAxes(axes, Max, low, Center, Center, Center);
        Assert.True(Pressed(horizontally, GamepadButtons.LeftStickRight));
        Assert.False(Pressed(horizontally, GamepadButtons.LeftStickDown));
        Assert.False(Pressed(horizontally, GamepadButtons.LeftStickUp));

        var vertically = GamepadButtons.FromAxes(axes, low, Max, Center, Center, Center);
        Assert.False(Pressed(vertically, GamepadButtons.LeftStickRight));
        Assert.True(Pressed(vertically, GamepadButtons.LeftStickDown));
    }

    [Fact]
    public void FromAxes_stick_keeps_previous_direction_near_diagonal_to_avoid_chatter()
    {
        var axes = GamepadButtons.Axes.X | GamepadButtons.Axes.Y;
        int x80 = Center + (int)(GamepadButtons.AxisHalfRange * 0.8);
        int y50 = Center + (int)(GamepadButtons.AxisHalfRange * 0.5);
        int x68 = Center + (int)(GamepadButtons.AxisHalfRange * 0.68);
        int y72 = Center + (int)(GamepadButtons.AxisHalfRange * 0.72);
        int x55 = Center + (int)(GamepadButtons.AxisHalfRange * 0.55);
        int y90 = Center + (int)(GamepadButtons.AxisHalfRange * 0.9);

        var right = GamepadButtons.FromAxes(axes, x80, y50, Center, Center, Center);
        Assert.True(Pressed(right, GamepadButtons.LeftStickRight));

        var nearDiagonal = GamepadButtons.FromAxes(axes, x68, y72, Center, Center, Center, previous: right);
        Assert.True(Pressed(nearDiagonal, GamepadButtons.LeftStickRight));
        Assert.False(Pressed(nearDiagonal, GamepadButtons.LeftStickDown));

        var down = GamepadButtons.FromAxes(axes, x55, y90, Center, Center, Center, previous: nearDiagonal);
        Assert.False(Pressed(down, GamepadButtons.LeftStickRight));
        Assert.True(Pressed(down, GamepadButtons.LeftStickDown));
    }

    [Fact]
    public void FromAxes_ignores_axes_the_device_does_not_have()
    {
        // Missing axes read as 0 from DirectInput; they must not become pressed buttons.
        var buttons = GamepadButtons.FromAxes(GamepadButtons.Axes.X, Min, 0, 0, 0, 0);

        Assert.True(Pressed(buttons, GamepadButtons.LeftStickLeft));
        Assert.False(Pressed(buttons, GamepadButtons.LeftStickUp));
        Assert.False(Pressed(buttons, GamepadButtons.RightTrigger));
        Assert.False(Pressed(buttons, GamepadButtons.LeftTrigger));
        Assert.False(Pressed(buttons, GamepadButtons.RightStickLeft));
    }

    [Fact]
    public void FromAxes_applies_hysteresis_between_press_and_release()
    {
        var axes = GamepadButtons.Axes.Z;
        int between = Center + (int)(GamepadButtons.AxisHalfRange * 0.45);

        var first = GamepadButtons.FromAxes(axes, Center, Center, between, Center, Center);
        Assert.False(Pressed(first, GamepadButtons.LeftTrigger));

        var held = GamepadButtons.FromAxes(axes, Center, Center, between, Center, Center, previous: first);
        Assert.False(Pressed(held, GamepadButtons.LeftTrigger));

        var pressed = GamepadButtons.FromAxes(axes, Center, Center, Max, Center, Center, previous: first);
        Assert.True(Pressed(pressed, GamepadButtons.LeftTrigger));

        var stillHeld = GamepadButtons.FromAxes(axes, Center, Center, between, Center, Center, previous: pressed);
        Assert.True(Pressed(stillHeld, GamepadButtons.LeftTrigger));

        var released = GamepadButtons.FromAxes(axes, Center, Center, Center, Center, Center, previous: stillHeld);
        Assert.False(Pressed(released, GamepadButtons.LeftTrigger));
    }

    [Fact]
    public void ApplySeparateTriggers_allows_both_triggers_down_at_once()
    {
        var axes = GamepadButtons.Axes.Z;
        var previous = GamepadButtons.FromAxes(axes, Center, Center, Center, Center, Center);
        var buttons = GamepadButtons.FromAxes(axes, Center, Center, Center, Center, Center, previous: previous);

        GamepadButtons.ApplySeparateTriggers(buttons, previous, 255, 255);

        Assert.True(Pressed(buttons, GamepadButtons.LeftTrigger));
        Assert.True(Pressed(buttons, GamepadButtons.RightTrigger));
    }

    [Fact]
    public void ApplySeparateTriggers_releases_between_hysteresis_thresholds()
    {
        var previous = new bool[GamepadButtons.TotalButtonCount];
        previous[GamepadButtons.LeftTrigger] = true;
        previous[GamepadButtons.RightTrigger] = true;
        var buttons = new bool[GamepadButtons.TotalButtonCount];

        GamepadButtons.ApplySeparateTriggers(buttons, previous, 100, 110);

        Assert.False(Pressed(buttons, GamepadButtons.LeftTrigger));
        Assert.True(Pressed(buttons, GamepadButtons.RightTrigger));
    }

    [Fact]
    public void FromAxes_preserves_physical_buttons()
    {
        var physical = new bool[32];
        physical[5] = true;

        var buttons = GamepadButtons.FromAxes(GamepadButtons.Axes.None, Center, Center, Center, Center, Center, physical);

        Assert.True(Pressed(buttons, 5));
        Assert.Equal(GamepadButtons.TotalButtonCount, buttons.Length);
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(1, "B")]
    [InlineData(2, "X")]
    [InlineData(3, "Y")]
    [InlineData(4, "LB")]
    [InlineData(5, "RB")]
    [InlineData(6, "View")]
    [InlineData(7, "Menu")]
    [InlineData(8, "Left Stick Button")]
    [InlineData(9, "Right Stick Button")]
    public void GetDisplayName_maps_physical_buttons_to_xbox_layout_names(int index, string expected)
    {
        Assert.Equal(expected, GamepadButtons.GetDisplayName(index));
    }

    [Fact]
    public void GetDisplayName_keeps_virtual_button_names()
    {
        Assert.Equal("LT", GamepadButtons.GetDisplayName(GamepadButtons.LeftTrigger));
        Assert.Equal("RT", GamepadButtons.GetDisplayName(GamepadButtons.RightTrigger));
        Assert.Equal("Left Stick Left", GamepadButtons.GetDisplayName(GamepadButtons.LeftStickLeft));
        Assert.Equal("Right Stick Down", GamepadButtons.GetDisplayName(GamepadButtons.RightStickDown));
    }

    [Fact]
    public void GetDisplayName_falls_back_to_button_number_past_xbox_layout()
    {
        Assert.Equal("Button 11", GamepadButtons.GetDisplayName(10));
        Assert.Equal("Button 33", GamepadButtons.GetDisplayName(32));
    }
}
