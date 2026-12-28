using MonitorTVSwitcher.Models;

namespace MonitorTVSwitcher.Services;

internal sealed record SwitchShortcut(
    string DevicePath,
    TriggerKind Kind,
    IReadOnlyList<int> Buttons,
    string Label,
    string? ConflictWith);

internal static class ShortcutRules
{
    public static bool AreEquivalent(
        TriggerKind kindA,
        IReadOnlyList<int> a,
        TriggerKind kindB,
        IReadOnlyList<int> b)
    {
        if (a.Count == 0 || b.Count == 0)
        {
            return false;
        }

        if (kindA == TriggerKind.Sequence && kindB == TriggerKind.Sequence)
        {
            return a.SequenceEqual(b);
        }

        if (kindA == TriggerKind.Chord && kindB == TriggerKind.Chord)
        {
            return a.Distinct().ToHashSet().SetEquals(b.Distinct());
        }

        // A combination and a sequence are different gestures. Only a single
        // button is the same input for both trigger kinds.
        return a.Count == 1 && b.Count == 1 && a[0] == b[0];
    }

    public static bool HasStrictSupersetChord(
        AppSettings settings,
        TriggerKind kind,
        IReadOnlyList<int> buttons)
    {
        if (kind != TriggerKind.Chord || buttons.Count == 0)
        {
            return false;
        }

        var set = buttons.ToHashSet();
        if (settings.MouseTriggerKind == TriggerKind.Chord
            && IsStrictSuperset(set, settings.MouseButtons))
        {
            return true;
        }

        if (settings.AltTabTriggerKind == TriggerKind.Chord
            && IsStrictSuperset(set, settings.AltTabButtons))
        {
            return true;
        }

        foreach (var display in settings.Displays)
        {
            if (display.TriggerKind == TriggerKind.Chord
                && IsStrictSuperset(set, display.Buttons))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsStrictSuperset(HashSet<int> set, IReadOnlyList<int> other)
    {
        if (other.Count == 0)
        {
            return false;
        }

        var otherSet = other.ToHashSet();
        return otherSet.Count > set.Count && otherSet.IsSupersetOf(set);
    }

    public static string? FindConflict(
        AppSettings settings,
        TriggerKind kind,
        IReadOnlyList<int> buttons,
        string? excludeDisplayPath = null,
        bool excludeMouse = false,
        bool excludeAltTab = false)
    {
        foreach (var display in settings.Displays)
        {
            if (display.Buttons.Count == 0)
            {
                continue;
            }

            if (excludeDisplayPath is not null
                && string.Equals(display.DevicePath, excludeDisplayPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (AreEquivalent(display.TriggerKind, display.Buttons, kind, buttons))
            {
                return GetDisplayLabel(display);
            }
        }

        if (!excludeMouse
            && settings.MouseButtons.Count > 0
            && AreEquivalent(settings.MouseTriggerKind, settings.MouseButtons, kind, buttons))
        {
            return "Mouse control";
        }

        if (!excludeAltTab
            && settings.AltTabButtons.Count > 0
            && AreEquivalent(settings.AltTabTriggerKind, settings.AltTabButtons, kind, buttons))
        {
            return "Alt+Tab";
        }

        return null;
    }

    public static IReadOnlyList<SwitchShortcut> GetSwitchShortcuts(AppSettings settings)
    {
        var shortcuts = new List<SwitchShortcut>();
        foreach (var display in settings.Displays)
        {
            if (display.Buttons.Count == 0)
            {
                continue;
            }

            string? conflict =
                FindConflict(
                    settings,
                    display.TriggerKind,
                    display.Buttons,
                    excludeDisplayPath: display.DevicePath,
                    excludeMouse: true)
                ?? FindConflict(
                    settings,
                    display.TriggerKind,
                    display.Buttons,
                    excludeDisplayPath: display.DevicePath,
                    excludeMouse: false);

            shortcuts.Add(new SwitchShortcut(
                display.DevicePath,
                display.TriggerKind,
                display.Buttons.ToList(),
                GetDisplayLabel(display),
                conflict));
        }

        return shortcuts;
    }

    public static string GetDisplayLabel(DisplayOverride display)
    {
        if (!string.IsNullOrWhiteSpace(display.Alias))
        {
            return display.Alias!;
        }

        return !string.IsNullOrWhiteSpace(display.DisplayName) ? display.DisplayName! : "TV";
    }
}
