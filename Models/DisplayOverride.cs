namespace MonitorTVSwitcher.Models;

public sealed class DisplayOverride
{
    public string DevicePath { get; set; } = "";
    public DisplayRole Role { get; set; } = DisplayRole.Auto;
    public string? PlaybackDeviceId { get; set; }
    public string? DisplayName { get; set; }
    public string? Alias { get; set; }
    public TriggerKind TriggerKind { get; set; } = TriggerKind.Chord;
    public List<int> Buttons { get; set; } = [];
}
