using Vortice.DirectInput;

namespace MonitorTVSwitcher.Services;

internal static class GamepadButtons
{
    public const int VirtualButtonBase = 128;
    public const int VirtualButtonCount = 10;
    public const int TotalButtonCount = VirtualButtonBase + VirtualButtonCount;

    public const int LeftTrigger = VirtualButtonBase + 0;
    public const int RightTrigger = VirtualButtonBase + 1;
    public const int LeftStickLeft = VirtualButtonBase + 2;
    public const int LeftStickRight = VirtualButtonBase + 3;
    public const int LeftStickUp = VirtualButtonBase + 4;
    public const int LeftStickDown = VirtualButtonBase + 5;
    public const int RightStickLeft = VirtualButtonBase + 6;
    public const int RightStickRight = VirtualButtonBase + 7;
    public const int RightStickUp = VirtualButtonBase + 8;
    public const int RightStickDown = VirtualButtonBase + 9;

    public const int AxisCenter = 32767;
    public const int AxisHalfRange = 32767;

    // 50% travel presses the digital button, 40% releases it. The gap keeps
    // an analog stick or trigger from chattering around the threshold.
    private const double PressThreshold = 0.5;
    private const double ReleaseThreshold = 0.4;

    [Flags]
    internal enum Axes
    {
        None = 0,
        X = 1,
        Y = 2,
        Z = 4,
        RotationX = 8,
        RotationY = 16
    }

    public static Axes DetectAxes(IDirectInputDevice8 device)
    {
        Axes axes = Axes.None;
        try
        {
            foreach (var obj in device.GetObjects(DeviceObjectTypeFlags.Axis))
            {
                if (obj.ObjectType == ObjectGuid.XAxis)
                {
                    axes |= Axes.X;
                }
                else if (obj.ObjectType == ObjectGuid.YAxis)
                {
                    axes |= Axes.Y;
                }
                else if (obj.ObjectType == ObjectGuid.ZAxis)
                {
                    axes |= Axes.Z;
                }
                else if (obj.ObjectType == ObjectGuid.RxAxis)
                {
                    axes |= Axes.RotationX;
                }
                else if (obj.ObjectType == ObjectGuid.RyAxis)
                {
                    axes |= Axes.RotationY;
                }
            }
        }
        catch
        {
            // Leave axes empty; physical buttons still work.
        }

        return axes;
    }

    public static bool[] FromState(JoystickState state, Axes axes, bool[]? previous = null)
    {
        return FromAxes(
            axes,
            state.X,
            state.Y,
            state.Z,
            state.RotationX,
            state.RotationY,
            state.Buttons,
            previous);
    }

    public static bool[] FromAxes(
        Axes axes,
        int x,
        int y,
        int z,
        int rotationX,
        int rotationY,
        bool[]? physical = null,
        bool[]? previous = null)
    {
        var buttons = new bool[TotalButtonCount];
        if (physical is not null)
        {
            Array.Copy(physical, buttons, Math.Min(physical.Length, VirtualButtonBase));
        }

        // 8BitDo in DirectInput mode reports both triggers on the Z axis:
        // Z+ is LT and Z- is RT.
        if (axes.HasFlag(Axes.Z))
        {
            SetAxisButton(buttons, LeftTrigger, z, positive: true, previous);
            SetAxisButton(buttons, RightTrigger, z, positive: false, previous);
        }

        if (axes.HasFlag(Axes.X))
        {
            SetAxisButton(buttons, LeftStickLeft, x, positive: false, previous);
            SetAxisButton(buttons, LeftStickRight, x, positive: true, previous);
        }

        if (axes.HasFlag(Axes.Y))
        {
            SetAxisButton(buttons, LeftStickUp, y, positive: false, previous);
            SetAxisButton(buttons, LeftStickDown, y, positive: true, previous);
        }

        if (axes.HasFlag(Axes.RotationX))
        {
            SetAxisButton(buttons, RightStickLeft, rotationX, positive: false, previous);
            SetAxisButton(buttons, RightStickRight, rotationX, positive: true, previous);
        }

        if (axes.HasFlag(Axes.RotationY))
        {
            SetAxisButton(buttons, RightStickUp, rotationY, positive: false, previous);
            SetAxisButton(buttons, RightStickDown, rotationY, positive: true, previous);
        }

        return buttons;
    }

    public static string GetDisplayName(int index)
    {
        return index switch
        {
            LeftTrigger => "LT",
            RightTrigger => "RT",
            LeftStickLeft => "Left Stick Left",
            LeftStickRight => "Left Stick Right",
            LeftStickUp => "Left Stick Up",
            LeftStickDown => "Left Stick Down",
            RightStickLeft => "Right Stick Left",
            RightStickRight => "Right Stick Right",
            RightStickUp => "Right Stick Up",
            RightStickDown => "Right Stick Down",
            >= 0 and < 10 => XboxButtonNames[index],
            _ => $"Button {index + 1}"
        };
    }

    // DirectInput physical button order for Xbox-layout pads in Xbox mode
    // (includes the 8BitDo Ultimate 2), matching joy.cpl.
    private static readonly string[] XboxButtonNames =
    [
        "A",
        "B",
        "X",
        "Y",
        "LB",
        "RB",
        "View",
        "Menu",
        "Left Stick Button",
        "Right Stick Button"
    ];

    private static void SetAxisButton(
        bool[] buttons,
        int index,
        int value,
        bool positive,
        bool[]? previous)
    {
        double normalized = (value - AxisCenter) / (double)AxisHalfRange;
        if (!positive)
        {
            normalized = -normalized;
        }

        bool wasDown = previous is not null && index < previous.Length && previous[index];
        double threshold = wasDown ? ReleaseThreshold : PressThreshold;
        buttons[index] = normalized >= threshold;
    }
}
