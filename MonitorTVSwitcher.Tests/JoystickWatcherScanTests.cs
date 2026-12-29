using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class JoystickWatcherScanTests
{
    [Fact]
    public void Empty_scan_removes_unhealthy_tracked_devices()
    {
        Guid device = Guid.NewGuid();

        var plan = JoystickWatcher.PlanScan([], [(device, false)]);

        var action = Assert.Single(plan);
        Assert.Equal(device, action.Guid);
        Assert.Equal(JoystickWatcher.DeviceScanActionKind.Remove, action.Kind);
    }

    [Fact]
    public void Empty_scan_keeps_healthy_tracked_devices()
    {
        Guid device = Guid.NewGuid();

        var plan = JoystickWatcher.PlanScan([], [(device, true)]);

        var action = Assert.Single(plan);
        Assert.Equal(device, action.Guid);
        Assert.Equal(JoystickWatcher.DeviceScanActionKind.Keep, action.Kind);
    }

    [Fact]
    public void Unhealthy_tracked_device_with_same_guid_is_recreated()
    {
        Guid device = Guid.NewGuid();

        var plan = JoystickWatcher.PlanScan([device], [(device, false)]);

        var action = Assert.Single(plan);
        Assert.Equal(device, action.Guid);
        Assert.Equal(JoystickWatcher.DeviceScanActionKind.Recreate, action.Kind);
    }

    [Fact]
    public void Healthy_tracked_device_with_same_guid_is_kept()
    {
        Guid device = Guid.NewGuid();

        var plan = JoystickWatcher.PlanScan([device], [(device, true)]);

        var action = Assert.Single(plan);
        Assert.Equal(device, action.Guid);
        Assert.Equal(JoystickWatcher.DeviceScanActionKind.Keep, action.Kind);
    }

    [Fact]
    public void Newly_enumerated_device_is_added()
    {
        Guid device = Guid.NewGuid();

        var plan = JoystickWatcher.PlanScan([device], []);

        var action = Assert.Single(plan);
        Assert.Equal(device, action.Guid);
        Assert.Equal(JoystickWatcher.DeviceScanActionKind.Add, action.Kind);
    }

    [Fact]
    public void Mixed_scan_removes_recreates_and_adds()
    {
        Guid reconnected = Guid.NewGuid();
        Guid gone = Guid.NewGuid();
        Guid added = Guid.NewGuid();

        var plan = JoystickWatcher.PlanScan(
            [reconnected, added],
            [(reconnected, false), (gone, true)]);

        Assert.Contains(plan, a => a.Guid == reconnected && a.Kind == JoystickWatcher.DeviceScanActionKind.Recreate);
        Assert.Contains(plan, a => a.Guid == gone && a.Kind == JoystickWatcher.DeviceScanActionKind.Remove);
        Assert.Contains(plan, a => a.Guid == added && a.Kind == JoystickWatcher.DeviceScanActionKind.Add);
        Assert.Equal(3, plan.Count);
    }

    [Fact]
    public void Empty_scan_and_no_tracked_devices_is_empty_plan()
    {
        Assert.Empty(JoystickWatcher.PlanScan([], []));
    }
}
