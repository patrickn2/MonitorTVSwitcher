using MonitorTVSwitcher.Models;

namespace MonitorTVSwitcher.Services;

internal static class ShortcutMigration
{
    public static bool TryMigrateLegacy(AppSettings settings, IReadOnlyList<DisplayInfo> displays)
    {
        if (settings.Buttons.Count == 0)
        {
            return false;
        }

        var tvDisplays = displays
            .Where(d => DisplayClassifier.Resolve(d, settings) == DisplayRole.Tv)
            .ToList();
        if (tvDisplays.Count == 0)
        {
            return false;
        }

        foreach (var tv in tvDisplays)
        {
            var target = settings.GetOrCreateOverride(tv.DevicePath);
            if (target.Buttons.Count > 0)
            {
                continue;
            }

            target.TriggerKind = settings.TriggerKind;
            target.Buttons = settings.Buttons.ToList();
            target.DisplayName = tv.MenuLabel;
            break;
        }

        settings.Buttons = [];
        settings.TriggerKind = TriggerKind.Chord;
        return true;
    }
}
