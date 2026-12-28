using MonitorTVSwitcher.Models;

namespace MonitorTVSwitcher.Services;

internal enum SwitchDecisionKind
{
    Switch,
    Stay
}

internal sealed record SwitchDecision(SwitchDecisionKind Kind, DisplayInfo? Target, string Status);

internal static class DisplaySwitchPlanner
{
    public static DisplayInfo? FindMonitor(IReadOnlyList<DisplayInfo> displays, AppSettings settings)
    {
        return displays
            .Where(d => DisplayClassifier.Resolve(d, settings) == DisplayRole.Monitor)
            .OrderByDescending(d => d.IsPrimary)
            .FirstOrDefault();
    }

    public static SwitchDecision Resolve(
        IReadOnlyList<DisplayInfo> displays,
        DisplayInfo? current,
        AppSettings settings,
        string targetDevicePath)
    {
        var target = displays.FirstOrDefault(d =>
            string.Equals(d.DevicePath, targetDevicePath, StringComparison.OrdinalIgnoreCase));
        var monitor = FindMonitor(displays, settings);

        if (target is not null)
        {
            if (current is not null
                && string.Equals(current.DevicePath, target.DevicePath, StringComparison.OrdinalIgnoreCase))
            {
                return monitor is not null
                    ? new SwitchDecision(SwitchDecisionKind.Switch, monitor, $"Switching to {DisplayLabels.Resolve(monitor, settings)}.")
                    : new SwitchDecision(SwitchDecisionKind.Stay, null, "No monitor display is available.");
            }

            return new SwitchDecision(SwitchDecisionKind.Switch, target, $"Switching to {DisplayLabels.Resolve(target, settings)}.");
        }

        bool currentIsMonitor = current is not null
            && DisplayClassifier.Resolve(current, settings) == DisplayRole.Monitor;
        if (currentIsMonitor)
        {
            return new SwitchDecision(SwitchDecisionKind.Stay, null, "The selected TV is not connected.");
        }

        if (monitor is not null)
        {
            return new SwitchDecision(SwitchDecisionKind.Switch, monitor, $"Switching to {DisplayLabels.Resolve(monitor, settings)}.");
        }

        return new SwitchDecision(SwitchDecisionKind.Stay, null, "No monitor display is available.");
    }
}
