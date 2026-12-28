using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Native;
using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class DisplayLabelsTests
{
    [Fact]
    public void Resolve_returns_alias_when_set()
    {
        var display = Display(@"\\?\DISPLAY#A", "Generic PnP Monitor");
        var settings = new AppSettings();
        settings.Displays.Add(new DisplayOverride
        {
            DevicePath = @"\\?\DISPLAY#A",
            Alias = "Main Monitor"
        });

        Assert.Equal("Main Monitor", DisplayLabels.Resolve(display, settings));
    }

    [Fact]
    public void Resolve_falls_back_to_friendly_name_when_alias_is_missing_or_blank()
    {
        var display = Display(@"\\?\DISPLAY#A", "Generic PnP Monitor");
        var settings = new AppSettings();
        settings.Displays.Add(new DisplayOverride
        {
            DevicePath = @"\\?\DISPLAY#A",
            Alias = "   "
        });

        Assert.Equal("Generic PnP Monitor", DisplayLabels.Resolve(display, settings));
        Assert.Equal("Generic PnP Monitor", DisplayLabels.Resolve(display, new AppSettings()));
    }

    [Fact]
    public void Resolve_matches_device_path_case_insensitively()
    {
        var display = Display(@"\\?\display#a", "Generic PnP Monitor");
        var settings = new AppSettings();
        settings.Displays.Add(new DisplayOverride
        {
            DevicePath = @"\\?\DISPLAY#A",
            Alias = "Main Monitor"
        });

        Assert.Equal("Main Monitor", DisplayLabels.Resolve(display, settings));
    }

    [Fact]
    public void ShortcutRules_prefers_alias_over_display_name()
    {
        var display = new DisplayOverride
        {
            DevicePath = @"\\?\DISPLAY#A",
            DisplayName = "Living Room TV",
            Alias = "TV Sala"
        };

        Assert.Equal("TV Sala", ShortcutRules.GetDisplayLabel(display));
    }

    [Fact]
    public void Planner_status_uses_alias()
    {
        var monitor = Display("M", "Generic PnP Monitor", isActive: true, isPrimary: true);
        var tv = Display("A", "Generic TV");
        var settings = new AppSettings();
        settings.Displays.Add(new DisplayOverride { DevicePath = "M", Role = DisplayRole.Monitor, Alias = "Desk" });
        settings.Displays.Add(new DisplayOverride { DevicePath = "A", Role = DisplayRole.Tv, Alias = "Living Room" });

        var decision = DisplaySwitchPlanner.Resolve([monitor, tv], monitor, settings, "A");

        Assert.Equal("Switching to Living Room.", decision.Status);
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
}
