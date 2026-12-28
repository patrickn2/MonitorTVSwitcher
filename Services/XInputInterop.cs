using System.Runtime.InteropServices;

namespace MonitorTVSwitcher.Services;

internal readonly record struct XInputPadState(
    bool Connected,
    ushort Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short LeftThumbX,
    short LeftThumbY,
    short RightThumbX,
    short RightThumbY);

internal readonly record struct ControllerInput(
    Guid Device,
    bool[] Buttons,
    int X,
    int Y,
    int RotationX,
    int RotationY);

internal static class XInputInterop
{
    private static bool _unavailable;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short LeftThumbX;
        public short LeftThumbY;
        public short RightThumbX;
        public short RightThumbY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeState
    {
        public uint PacketNumber;
        public NativeGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern int XInputGetState(uint userIndex, out NativeState state);

    public static XInputPadState Poll(int slot)
    {
        if (_unavailable)
        {
            return default;
        }

        try
        {
            if (XInputGetState((uint)slot, out var state) != 0)
            {
                return default;
            }

            var gamepad = state.Gamepad;
            return new XInputPadState(
                Connected: true,
                gamepad.Buttons,
                gamepad.LeftTrigger,
                gamepad.RightTrigger,
                gamepad.LeftThumbX,
                gamepad.LeftThumbY,
                gamepad.RightThumbX,
                gamepad.RightThumbY);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _unavailable = true;
            return default;
        }
    }
}

internal static class ControllerMatcher
{
    private const ushort XInputDpadMask = 0x000F;
    private const double StickThreshold = 0.4;

    // DirectInput physical button order for Xbox-layout pads in Xbox mode.
    private static readonly ushort[] DInputToXInputButtons =
    [
        0x1000, // A
        0x2000, // B
        0x4000, // X
        0x8000, // Y
        0x0100, // LB
        0x0200, // RB
        0x0020, // View / Back
        0x0010, // Menu / Start
        0x0040, // Left Stick Button
        0x0080  // Right Stick Button
    ];

    public static void AssignSlots(
        IReadOnlyList<ControllerInput> devices,
        IReadOnlyList<XInputPadState> pads,
        Dictionary<Guid, int> assignments)
    {
        var presentDevices = devices.Select(d => d.Device).ToHashSet();
        foreach (var device in assignments.Keys.ToList())
        {
            int slot = assignments[device];
            if (!presentDevices.Contains(device)
                || slot < 0
                || slot >= pads.Count
                || !pads[slot].Connected)
            {
                assignments.Remove(device);
            }
        }

        if (devices.Count == 1 && !assignments.ContainsKey(devices[0].Device))
        {
            int? connectedSlot = null;
            bool ambiguous = false;
            for (int slot = 0; slot < pads.Count; slot++)
            {
                if (!pads[slot].Connected || assignments.ContainsValue(slot))
                {
                    continue;
                }

                if (connectedSlot is not null)
                {
                    ambiguous = true;
                    break;
                }

                connectedSlot = slot;
            }

            if (connectedSlot is not null && !ambiguous)
            {
                assignments[devices[0].Device] = connectedSlot.Value;
                return;
            }
        }

        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int slot = 0; slot < pads.Count; slot++)
            {
                if (!pads[slot].Connected || assignments.ContainsValue(slot))
                {
                    continue;
                }

                Guid? match = null;
                bool multipleMatches = false;
                foreach (var device in devices)
                {
                    if (assignments.ContainsKey(device.Device))
                    {
                        continue;
                    }

                    if (!Matches(device.Buttons, device.X, device.Y, device.RotationX, device.RotationY, pads[slot]))
                    {
                        continue;
                    }

                    if (match is not null)
                    {
                        multipleMatches = true;
                        break;
                    }

                    match = device.Device;
                }

                if (match is not null && !multipleMatches)
                {
                    assignments[match.Value] = slot;
                    changed = true;
                }
            }
        }
    }

    public static bool Matches(
        bool[] buttons,
        int x,
        int y,
        int rotationX,
        int rotationY,
        XInputPadState pad)
    {
        if (!pad.Connected)
        {
            return false;
        }

        ushort dInputMask = 0;
        int physicalLimit = Math.Min(GamepadButtons.VirtualButtonBase, buttons.Length);
        for (int i = 0; i < physicalLimit; i++)
        {
            if (!buttons[i])
            {
                continue;
            }

            if (i >= DInputToXInputButtons.Length)
            {
                return false;
            }

            dInputMask |= DInputToXInputButtons[i];
        }

        ushort xInputMask = (ushort)(pad.Buttons & ~XInputDpadMask);
        if (dInputMask != xInputMask)
        {
            return false;
        }

        int dInputLeft = StickDirection(NormalizeDInput(x), NormalizeDInput(y));
        int xInputLeft = StickDirection(pad.LeftThumbX / 32768.0, -pad.LeftThumbY / 32768.0);
        if (dInputLeft != xInputLeft)
        {
            return false;
        }

        int dInputRight = StickDirection(NormalizeDInput(rotationX), NormalizeDInput(rotationY));
        int xInputRight = StickDirection(pad.RightThumbX / 32768.0, -pad.RightThumbY / 32768.0);
        if (dInputRight != xInputRight)
        {
            return false;
        }

        // Two idle controllers look identical, so wait for a real input signal
        // before deciding which XInput slot belongs to which DirectInput device.
        return dInputMask != 0 || dInputLeft != 0 || dInputRight != 0;
    }

    private static double NormalizeDInput(int value)
    {
        return Math.Clamp(
            (value - GamepadButtons.AxisCenter) / (double)GamepadButtons.AxisHalfRange,
            -1.0,
            1.0);
    }

    private static int StickDirection(double x, double y)
    {
        if (Math.Sqrt((x * x) + (y * y)) < StickThreshold)
        {
            return 0;
        }

        if (Math.Abs(x) >= Math.Abs(y))
        {
            return x > 0 ? 1 : 2;
        }

        return y > 0 ? 3 : 4;
    }
}
