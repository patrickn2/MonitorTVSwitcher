using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Native;
using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class DisplaySwitchPlannerTests
{
    [Fact]
    public void Resolve_monitor_to_available_tv_switches_to_tv()
    {
        var monitor = Display("M", "Monitor", isActive: true, isPrimary: true);
        var tv = Display("A", "TV A");
        var settings = Roles(("M", DisplayRole.Monitor), ("A", DisplayRole.Tv));

        var decision = DisplaySwitchPlanner.Resolve([monitor, tv], monitor, settings, "A");

        Assert.Equal(SwitchDecisionKind.Switch, decision.Kind);
        Assert.Equal("A", decision.Target?.DevicePath);
    }

    [Fact]
    public void Resolve_same_tv_returns_to_monitor()
    {
        var monitor = Display("M", "Monitor", isPrimary: true);
        var tv = Display("A", "TV A", isActive: true);
        var settings = Roles(("M", DisplayRole.Monitor), ("A", DisplayRole.Tv));

        var decision = DisplaySwitchPlanner.Resolve([monitor, tv], tv, settings, "A");

        Assert.Equal(SwitchDecisionKind.Switch, decision.Kind);
        Assert.Equal("M", decision.Target?.DevicePath);
    }

    [Fact]
    public void Resolve_other_tv_target_available_switches_to_target_tv()
    {
        var monitor = Display("M", "Monitor", isPrimary: true);
        var tvA = Display("A", "TV A", isActive: true);
        var tvB = Display("B", "TV B");
        var settings = Roles(
            ("M", DisplayRole.Monitor),
            ("A", DisplayRole.Tv),
            ("B", DisplayRole.Tv));

        var decision = DisplaySwitchPlanner.Resolve([monitor, tvA, tvB], tvA, settings, "B");

        Assert.Equal(SwitchDecisionKind.Switch, decision.Kind);
        Assert.Equal("B", decision.Target?.DevicePath);
    }

    [Fact]
    public void Resolve_unavailable_target_on_tv_returns_to_monitor()
    {
        var monitor = Display("M", "Monitor", isPrimary: true);
        var tvA = Display("A", "TV A", isActive: true);
        var settings = Roles(
            ("M", DisplayRole.Monitor),
            ("A", DisplayRole.Tv),
            ("B", DisplayRole.Tv));

        var decision = DisplaySwitchPlanner.Resolve([monitor, tvA], tvA, settings, "B");

        Assert.Equal(SwitchDecisionKind.Switch, decision.Kind);
        Assert.Equal("M", decision.Target?.DevicePath);
    }

    [Fact]
    public void Resolve_unavailable_target_on_monitor_stays_with_not_connected()
    {
        var monitor = Display("M", "Monitor", isActive: true, isPrimary: true);
        var tvA = Display("A", "TV A");
        var settings = Roles(
            ("M", DisplayRole.Monitor),
            ("A", DisplayRole.Tv),
            ("B", DisplayRole.Tv));

        var decision = DisplaySwitchPlanner.Resolve([monitor, tvA], monitor, settings, "B");

        Assert.Equal(SwitchDecisionKind.Stay, decision.Kind);
        Assert.Null(decision.Target);
        Assert.Equal("The selected TV is not connected.", decision.Status);
    }

    [Fact]
    public void Resolve_does_not_use_tv_as_monitor_when_no_monitor_resolved()
    {
        var tvA = Display("A", "TV A", isActive: true);
        var tvB = Display("B", "TV B", isPrimary: true);
        var settings = Roles(("A", DisplayRole.Tv), ("B", DisplayRole.Tv));

        var decision = DisplaySwitchPlanner.Resolve([tvA, tvB], tvA, settings, "A");

        Assert.Equal(SwitchDecisionKind.Stay, decision.Kind);
        Assert.Null(decision.Target);
        Assert.Equal("No monitor display is available.", decision.Status);
    }

    [Fact]
    public void FindMonitor_prefers_primary_when_multiple_monitors()
    {
        var first = Display("M1", "Monitor 1", isPrimary: false);
        var second = Display("M2", "Monitor 2", isPrimary: true);
        var settings = Roles(("M1", DisplayRole.Monitor), ("M2", DisplayRole.Monitor));

        var monitor = DisplaySwitchPlanner.FindMonitor([first, second], settings);

        Assert.Equal("M2", monitor?.DevicePath);
    }

    private static DisplayInfo Display(string path, string name, bool isActive = false, bool isPrimary = false) => new()
    {
        AdapterId = default,
        TargetId = 0,
        SourceId = 0,
        DevicePath = path,
        FriendlyName = name,
        GdiDeviceName = name,
        OutputTechnology = OutputTechnology.Hdmi,
        IsActive = isActive,
        IsPrimary = isPrimary,
        IsAvailable = true
    };

    private static AppSettings Roles(params (string Path, DisplayRole Role)[] roles)
    {
        var settings = new AppSettings();
        foreach (var (path, role) in roles)
        {
            settings.Displays.Add(new DisplayOverride { DevicePath = path, Role = role });
        }

        return settings;
    }
}
