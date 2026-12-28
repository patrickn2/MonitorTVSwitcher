using System.Runtime.InteropServices;

namespace MonitorTVSwitcher.Native;

internal static class SendInputInterop
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint MouseMove = 0x0001;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint MouseRightDown = 0x0008;
    private const uint MouseRightUp = 0x0010;
    private const uint KeyEventKeyUp = 0x0002;
    private const ushort VkLeftMenu = 0x00A4;
    private const ushort VkTab = 0x0009;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    public static void Move(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
        {
            return;
        }

        if (!GetCursorPos(out POINT point))
        {
            return;
        }

        SetCursorPos(point.X + dx, point.Y + dy);
    }

    public static void LeftDown() => Send(MouseLeftDown);
    public static void LeftUp() => Send(MouseLeftUp);
    public static void RightDown() => Send(MouseRightDown);
    public static void RightUp() => Send(MouseRightUp);

    public static void AltDown() => SendKey(VkLeftMenu, keyUp: false);
    public static void AltUp() => SendKey(VkLeftMenu, keyUp: true);

    public static void TapTab()
    {
        var inputs = new INPUT[2];
        inputs[0] = KeyInput(VkTab, keyUp: false);
        inputs[1] = KeyInput(VkTab, keyUp: true);
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void Send(uint flags, int dx = 0, int dy = 0)
    {
        var inputs = new INPUT[1];
        inputs[0].type = InputMouse;
        inputs[0].union.mouse.dx = dx;
        inputs[0].union.mouse.dy = dy;
        inputs[0].union.mouse.dwFlags = flags;
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void SendKey(ushort virtualKey, bool keyUp)
    {
        var inputs = new INPUT[1];
        inputs[0] = KeyInput(virtualKey, keyUp);
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    private static INPUT KeyInput(ushort virtualKey, bool keyUp)
    {
        var input = new INPUT { type = InputKeyboard };
        input.union.keyboard.wVk = virtualKey;
        input.union.keyboard.dwFlags = keyUp ? KeyEventKeyUp : 0;
        return input;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mouse;

        [FieldOffset(0)]
        public KEYBDINPUT keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nuint dwExtraInfo;
    }
}
