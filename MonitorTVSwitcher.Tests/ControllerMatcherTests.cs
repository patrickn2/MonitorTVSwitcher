using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class ControllerMatcherTests
{
    private const int Center = GamepadButtons.AxisCenter;

    [Fact]
    public void Matches_xbox_buttons_and_stick_directions()
    {
        var physical = new bool[32];
        physical[0] = true; // A
        physical[4] = true; // LB
        var pad = new XInputPadState(
            Connected: true,
            Buttons: 0x1000 | 0x0100,
            LeftTrigger: 0,
            RightTrigger: 0,
            LeftThumbX: 30000,
            LeftThumbY: 0,
            RightThumbX: 0,
            RightThumbY: 0);

        Assert.True(ControllerMatcher.Matches(physical, 64000, Center, Center, Center, pad));
    }

    [Fact]
    public void Matches_rejects_controller_with_different_stick_direction()
    {
        var physical = new bool[32];
        var pad = new XInputPadState(
            Connected: true,
            Buttons: 0,
            LeftTrigger: 0,
            RightTrigger: 0,
            LeftThumbX: -30000,
            LeftThumbY: 0,
            RightThumbX: 0,
            RightThumbY: 0);

        Assert.False(ControllerMatcher.Matches(physical, 64000, Center, Center, Center, pad));
    }

    [Fact]
    public void Matches_rejects_idle_controllers_because_identity_is_ambiguous()
    {
        var physical = new bool[32];
        var pad = new XInputPadState(true, 0, 0, 0, 0, 0, 0, 0);

        Assert.False(ControllerMatcher.Matches(physical, Center, Center, Center, Center, pad));
    }

    [Fact]
    public void Matches_rejects_disconnected_pad()
    {
        var physical = new bool[32];
        physical[0] = true;
        var pad = new XInputPadState(false, 0x1000, 0, 0, 0, 0, 0, 0);

        Assert.False(ControllerMatcher.Matches(physical, Center, Center, Center, Center, pad));
    }

    [Fact]
    public void AssignSlots_pairs_a_single_controller_with_the_only_connected_pad()
    {
        Guid device = Guid.NewGuid();
        var assignments = new Dictionary<Guid, int>();
        ControllerMatcher.AssignSlots(
            [new ControllerInput(device, new bool[32], Center, Center, Center, Center)],
            [IdlePad(), default, default, default],
            assignments);

        Assert.Equal(0, assignments[device]);
    }

    [Fact]
    public void AssignSlots_waits_for_a_button_before_mapping_multiple_controllers()
    {
        Guid a = Guid.NewGuid();
        Guid b = Guid.NewGuid();
        var assignments = new Dictionary<Guid, int>();
        var idleA = new ControllerInput(a, new bool[32], Center, Center, Center, Center);
        var idleB = new ControllerInput(b, new bool[32], Center, Center, Center, Center);

        ControllerMatcher.AssignSlots(
            [idleA, idleB],
            [IdlePad(), IdlePad(), default, default],
            assignments);

        Assert.Empty(assignments);

        var pressedA = new bool[32];
        pressedA[0] = true;
        var pad0 = IdlePad() with { Buttons = 0x1000 };
        ControllerMatcher.AssignSlots(
            [new ControllerInput(a, pressedA, Center, Center, Center, Center), idleB],
            [pad0, IdlePad(), default, default],
            assignments);

        Assert.Equal(0, assignments[a]);
        Assert.False(assignments.ContainsKey(b));
    }

    [Fact]
    public void AssignSlots_removes_mapping_when_device_or_pad_disappears()
    {
        Guid a = Guid.NewGuid();
        var assignments = new Dictionary<Guid, int> { [a] = 1 };
        var device = new ControllerInput(a, new bool[32], Center, Center, Center, Center);

        ControllerMatcher.AssignSlots([device], [default, default, default, default], assignments);

        Assert.Empty(assignments);
    }

    private static XInputPadState IdlePad()
    {
        return new XInputPadState(true, 0, 0, 0, 0, 0, 0, 0);
    }

    [Fact]
    public void Matches_ignores_dpad_and_virtual_buttons()
    {
        var physical = new bool[GamepadButtons.TotalButtonCount];
        physical[GamepadButtons.LeftTrigger] = true;
        physical[GamepadButtons.LeftStickRight] = true;
        var pad = new XInputPadState(
            Connected: true,
            Buttons: 0x0001,
            LeftTrigger: 0,
            RightTrigger: 0,
            LeftThumbX: 30000,
            LeftThumbY: 0,
            RightThumbX: 0,
            RightThumbY: 0);

        Assert.True(ControllerMatcher.Matches(physical, 64000, Center, Center, Center, pad));
    }
}
