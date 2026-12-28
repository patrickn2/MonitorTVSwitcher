using MonitorTVSwitcher.Models;

namespace MonitorTVSwitcher.Services;

internal static class ShortcutSettings
{
    public static bool HasBinding(AppSettings settings, RecordTarget target, string? displayPath = null)
    {
        return target switch
        {
            RecordTarget.Mouse => settings.MouseButtons.Count > 0,
            RecordTarget.AltTab => settings.AltTabButtons.Count > 0,
            RecordTarget.LeftClick => settings.MouseLeftButton >= 0,
            RecordTarget.RightClick => settings.MouseRightButton >= 0,
            RecordTarget.DisplaySwitch => FindDisplay(settings, displayPath)?.Buttons.Count > 0,
            _ => false
        };
    }

    public static void Clear(AppSettings settings, RecordTarget target, string? displayPath = null)
    {
        switch (target)
        {
            case RecordTarget.Mouse:
                settings.MouseButtons = [];
                break;
            case RecordTarget.AltTab:
                settings.AltTabButtons = [];
                break;
            case RecordTarget.LeftClick:
                settings.MouseLeftButton = -1;
                break;
            case RecordTarget.RightClick:
                settings.MouseRightButton = -1;
                break;
            case RecordTarget.DisplaySwitch:
                var display = FindDisplay(settings, displayPath);
                if (display is not null)
                {
                    display.Buttons = [];
                }
                break;
        }
    }

    private static DisplayOverride? FindDisplay(AppSettings settings, string? displayPath)
    {
        if (displayPath is null)
        {
            return null;
        }

        return settings.Displays.FirstOrDefault(d =>
            string.Equals(d.DevicePath, displayPath, StringComparison.OrdinalIgnoreCase));
    }
}
