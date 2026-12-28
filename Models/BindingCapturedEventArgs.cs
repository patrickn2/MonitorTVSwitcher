namespace MonitorTVSwitcher.Models;

internal sealed record BindingCapturedEventArgs(
    IReadOnlyList<int> Buttons,
    RecordTarget Target,
    TriggerKind Kind,
    string? DisplayPath);
