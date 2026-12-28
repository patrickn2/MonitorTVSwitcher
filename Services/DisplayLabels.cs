using MonitorTVSwitcher.Models;

namespace MonitorTVSwitcher.Services;

internal static class DisplayLabels
{
    public static string Resolve(DisplayInfo display, AppSettings settings)
    {
        var mapping = settings.Displays.FirstOrDefault(d =>
            string.Equals(d.DevicePath, display.DevicePath, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(mapping?.Alias) ? display.MenuLabel : mapping!.Alias!.Trim();
    }
}
