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

    // When a stick is near a diagonal, keep the direction that is already held
    // until the other axis clearly wins. This stops the virtual direction from
    // flickering between two buttons and breaking exact chord matching.
    private const double DominanceMargin = 0.05;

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

        bool hasX = axes.HasFlag(Axes.X);
        bool hasY = axes.HasFlag(Axes.Y);
        if (hasX || hasY)
        {
            SetStickButtons(
                buttons,
                hasX,
                hasX ? NormalizeAxis(x) : 0,
                hasY,
                hasY ? NormalizeAxis(y) : 0,
                LeftStickLeft,
                LeftStickRight,
                LeftStickUp,
                LeftStickDown,
                previous);
        }

        bool hasRotationX = axes.HasFlag(Axes.RotationX);
        bool hasRotationY = axes.HasFlag(Axes.RotationY);
        if (hasRotationX || hasRotationY)
        {
            SetStickButtons(
                buttons,
                hasRotationX,
                hasRotationX ? NormalizeAxis(rotationX) : 0,
                hasRotationY,
                hasRotationY ? NormalizeAxis(rotationY) : 0,
                RightStickLeft,
                RightStickRight,
                RightStickUp,
                RightStickDown,
                previous);
        }

        return buttons;
    }

    public static void ApplySeparateTriggers(
        bool[] buttons,
        bool[]? previous,
        int leftValue,
        int rightValue)
    {
        SetNormalizedButton(buttons, LeftTrigger, Math.Clamp(leftValue / 255.0, 0.0, 1.0), previous);
        SetNormalizedButton(buttons, RightTrigger, Math.Clamp(rightValue / 255.0, 0.0, 1.0), previous);
    }

    public static bool IsStickDirection(int index)
    {
        return index >= LeftStickLeft && index <= RightStickDown;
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

    private static double NormalizeAxis(int value)
    {
        return Math.Clamp((value - AxisCenter) / (double)AxisHalfRange, -1.0, 1.0);
    }

    private static void SetStickButtons(
        bool[] buttons,
        bool hasHorizontal,
        double horizontal,
        bool hasVertical,
        double vertical,
        int horizontalNegativeIndex,
        int horizontalPositiveIndex,
        int verticalNegativeIndex,
        int verticalPositiveIndex,
        bool[]? previous)
    {
        buttons[horizontalNegativeIndex] = false;
        buttons[horizontalPositiveIndex] = false;
        buttons[verticalNegativeIndex] = false;
        buttons[verticalPositiveIndex] = false;

        bool wasHorizontalNegative = IsPressed(previous, horizontalNegativeIndex);
        bool wasHorizontalPositive = IsPressed(previous, horizontalPositiveIndex);
        bool wasVerticalNegative = IsPressed(previous, verticalNegativeIndex);
        bool wasVerticalPositive = IsPressed(previous, verticalPositiveIndex);

        bool horizontalNegative = hasHorizontal
            && -horizontal >= (wasHorizontalNegative ? ReleaseThreshold : PressThreshold);
        bool horizontalPositive = hasHorizontal
            && horizontal >= (wasHorizontalPositive ? ReleaseThreshold : PressThreshold);
        bool verticalNegative = hasVertical
            && -vertical >= (wasVerticalNegative ? ReleaseThreshold : PressThreshold);
        bool verticalPositive = hasVertical
            && vertical >= (wasVerticalPositive ? ReleaseThreshold : PressThreshold);

        int horizontalDirection = horizontalNegative ? -1 : horizontalPositive ? 1 : 0;
        int verticalDirection = verticalNegative ? -1 : verticalPositive ? 1 : 0;
        if (horizontalDirection == 0 && verticalDirection == 0)
        {
            return;
        }

        bool chooseHorizontal;
        if (horizontalDirection == 0)
        {
            chooseHorizontal = false;
        }
        else if (verticalDirection == 0)
        {
            chooseHorizontal = true;
        }
        else
        {
            double horizontalMagnitude = Math.Abs(horizontal);
            double verticalMagnitude = Math.Abs(vertical);
            bool wasHorizontal = wasHorizontalNegative || wasHorizontalPositive;
            bool wasVertical = wasVerticalNegative || wasVerticalPositive;
            if (wasHorizontal && !wasVertical)
            {
                chooseHorizontal = horizontalMagnitude + DominanceMargin >= verticalMagnitude;
            }
            else if (wasVertical && !wasHorizontal)
            {
                chooseHorizontal = horizontalMagnitude > verticalMagnitude + DominanceMargin;
            }
            else
            {
                chooseHorizontal = horizontalMagnitude >= verticalMagnitude;
            }
        }

        if (chooseHorizontal)
        {
            buttons[horizontalDirection < 0 ? horizontalNegativeIndex : horizontalPositiveIndex] = true;
        }
        else
        {
            buttons[verticalDirection < 0 ? verticalNegativeIndex : verticalPositiveIndex] = true;
        }
    }

    private static bool IsPressed(bool[]? buttons, int index)
    {
        return buttons is not null && index < buttons.Length && buttons[index];
    }

    private static void SetAxisButton(
        bool[] buttons,
        int index,
        int value,
        bool positive,
        bool[]? previous)
    {
        double normalized = NormalizeAxis(value);
        if (!positive)
        {
            normalized = -normalized;
        }

        SetNormalizedButton(buttons, index, normalized, previous);
    }

    private static void SetNormalizedButton(
        bool[] buttons,
        int index,
        double normalized,
        bool[]? previous)
    {
        bool wasDown = IsPressed(previous, index);
        double threshold = wasDown ? ReleaseThreshold : PressThreshold;
        buttons[index] = normalized >= threshold;
    }
}
