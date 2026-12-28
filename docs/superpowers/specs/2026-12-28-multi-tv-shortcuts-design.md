# Multiple TV Switch Shortcuts — Design

## Intent

Support one monitor and multiple TVs. Each TV gets its own gamepad shortcut so
the user can jump directly to any TV from the monitor, and return to the
monitor by pressing that TV's shortcut again.

## Behavior

Let `current` be the active display and `target` be the TV whose shortcut fired.

- If `current` is `target`: switch to the monitor.
- Else if `target` is available (present in the current display enumeration):
  switch to `target`.
- Else (`target` not connected/available):
  - If `current` is not the monitor, switch to the monitor.
  - If `current` is already the monitor, do nothing and report
    "The selected TV is not connected." (or equivalent status).

Additional rules:

- Shortcuts are evaluated for every configured TV, including a disconnected TV
  that has a saved shortcut, so pressing TV B's shortcut while on TV A can fall
  back to the monitor when TV B is unavailable.
- The mouse-mode shortcut is evaluated first, as today. If it fires, no display
  shortcut is evaluated for that poll. Display shortcuts continue to work while
  mouse mode is on, with the configured left/right click buttons filtered out
  of the snapshots (existing behavior).
- One switch at a time; triggers are ignored while `DisplaySwitchService.IsBusy`.
- The tray menu stays a flat list of connected displays and does not change.

## Goals

- Configure one shortcut per TV, with the same trigger kinds (Chord/Sequence)
  and recording UX as today.
- Direct monitor → TV, TV → monitor, and TV A → TV B switching.
- Unavailable-target fallback to the monitor.
- Keep existing per-display role, sound, resolution, and HDR behavior.
- Migrate existing v1.1 single-shortcut settings without losing the binding.

## Non-goals

- Multiple monitors / multiple return targets.
- A single shortcut that cycles through TVs.
- Simultaneous multi-display topologies (the app remains exclusive-display).
- Changing mouse-mode bindings or switch timing constants.

## Anti-goals

- A shortcut silently firing the wrong TV because two TVs share a binding.
- Losing the existing configured shortcut after upgrade.
- Blocking the UI/poll thread with display enumeration or synchronous rescans.

## Constraints

- .NET 10 WinForms, `Vortice.DirectInput`, existing model/event style, no new
  packages.
- Settings must round-trip through `System.Text.Json` with camelCase names and
  enum strings; old `settings.json` files must still load.
- Keep the existing settings window icon/gamepad-mouse title-bar handling and
  hide-on-close behavior.
- Recording must tolerate staggered chord releases (`ChordReleaseGraceMs = 300`
  in `JoystickWatcher`) and sequences (`SequenceTimeoutMs = 800`).
- Switching must keep using the existing `DisplayService.SetExclusive`,
  mode/HDR, and audio pipeline.

## Approaches

1. **Per-TV blocks in the "Monitor switch" group (chosen).** Store the shortcut
   on each display's `DisplayOverride` (`TriggerKind`, `Buttons`, plus a
   `DisplayName` cache). Settings renders a compact block per TV: TV name,
   Chord/Sequence radio buttons, binding label, Record/Stop. Matches how role
   and sound are already stored per display and survives device path reuse.
2. **Separate shortcut list with a TV picker.** Allows pre-configuring an
   unplugged TV with a dropdown, but duplicates the display list, adds list
   management/ordering, and still needs duplicate-binding handling. Rejected
   as heavier than needed.
3. **Inline record controls in the Displays table.** Least space, but the
   560 px table already has four columns (Display/Role/Sound/Switch); adding
   shortcut controls crowds it and loses a clear per-TV prompt. Rejected.

## Design

### Data model (`Models/DisplayOverride.cs`)

Add:

- `string? DisplayName { get; set; }` — last known friendly name, so offline
  TVs with saved shortcuts still have a readable label.
- `TriggerKind TriggerKind { get; set; }` — defaults to `Chord`.
- `List<int> Buttons { get; set; }` — empty means no shortcut configured.

Keep legacy `AppSettings.TriggerKind` and `AppSettings.Buttons` only for
deserializing old files and migration. New code never reads them as active
shortcuts after migration.

### Which shortcuts are active

A display override contributes a switch shortcut when `Buttons` is non-empty
and:

- the display is connected and `DisplayClassifier.Resolve(display, settings)`
  is `DisplayRole.Tv`, or
- the display is not currently connected and its override `Role` is not
  `DisplayRole.Monitor` (Auto or Tv).

Changing a display's role to Monitor clears that display's saved shortcut, so
a hidden binding cannot later resurface or block another TV from recording it.
Changing the role back to TV/Auto starts with no shortcut. Offline overrides
with saved shortcuts (Role Auto/Tv) remain active so an unavailable target can
still fall back to the monitor.

### Matching (`Services/JoystickWatcher.cs`)

- Replace the single `Triggered` event and single chord/sequence state with a
  `SwitchTriggered` event carrying the target's `DevicePath`, plus per-target
  armed/sequence state keyed by `DevicePath` (pruned when the target is no
  longer configured).
- Evaluate each active TV shortcut independently per poll. At most one switch
  fires per poll.
- Chord matching requires the exact button set (no extra buttons held). A chord
  that is a strict subset of another configured chord waits until release, so
  pressing the longer combination cannot trigger the shorter one while the
  extra button is still being pressed. Any extra button pressed during the
  gesture blocks the shorter chord until all of its buttons are released.
- Recording: `BeginRecord(kind, target, displayPath)` remembers the display
  being recorded. `BindingCaptured` carries buttons, target type, and display
  path so `SettingsForm` applies the captured buttons to the right TV.
- Conflict rules (`ShortcutRules` helper): a captured binding is rejected with
  a message naming the conflict if it is equivalent to any other saved TV
  shortcut (including offline TVs) or the mouse toggle shortcut. Two sequences
  conflict only when their ordered lists match; two chords conflict when they
  use the same button set (chord order is ignored); a chord and a sequence only
  conflict when both are a single button on the same button (a combination and
  a multi-button sequence are different gestures and can share buttons).
- Conflicts from manual edits, legacy data, or migration are also enforced
  outside the Record button: at runtime, TV shortcuts that conflict with
  another TV shortcut are suppressed (never fired) and their Settings block
  shows a warning until re-recorded; a TV shortcut conflicting with the mouse
  shortcut stays suppressed behind the existing mouse-first precedence and is
  flagged the same way. No conflicting TV shortcut may silently fire.

### Switching (`Services/DisplaySwitchService.cs` + planner)

Extract a pure `DisplaySwitchPlanner.Resolve(displays, current, settings,
targetDevicePath)` returning either switch-to-display, stay-with-status, or
no-op, so it can be unit tested without Win32 enumeration.

- `ToggleFromJoystick(string targetDevicePath)` calls the planner, logs the
  decision, then reuses `SwitchTo(path)` for a switch or sets status for a
  stay/unavailable outcome.
- Monitor lookup: the return monitor must be a connected display resolved as
  `DisplayRole.Monitor`; if several, prefer the primary one. Never fall back to
  a display resolved as TV, even if it is primary. If none resolves as Monitor,
  stay with "No monitor display is available."
- Existing `PerformSwitch` stays: `LastMonitorPlaybackDeviceId` is captured
  when leaving the monitor, TV audio is applied per TV mapping, and returning
  to the monitor restores the saved playback device.

### Settings UI (`Forms/SettingsForm.cs`)

- The "Monitor switch" group is rebuilt dynamically from the active TV
  shortcuts: connected TVs resolved as Tv plus offline overrides with saved
  shortcuts and Role != Monitor.
- Each TV block shows: bold TV label (disambiguated with the GDI name if two
  TVs share a friendly name), a row with Chord/Sequence radio buttons, and a
  binding label with Record/Stop. Empty shortcut shows "Not set".
- Recording is per TV. Starting a recording on one TV cancels any other active
  recording. Hiding/closing Settings cancels recording as today.
- Changing a display's role rebuilds the switch blocks so a display becoming/
  leaving TV updates the UI immediately. Changing a role to Monitor clears its
  saved shortcut (and role changes re-run conflict validation for saved data).
- If the blocks exceed available space, the form/group scrolls; existing
  Displays table behavior stays.
- Save on every change as today.
- Update `DisplayOverride.DisplayName` whenever display rows are enumerated.

### Migration

Add a small migration helper (e.g. `ShortcutMigration.TryMigrateLegacy(settings,
displays)`):

- If legacy `AppSettings.Buttons` is empty, do nothing.
- Choose the first connected display resolved as Tv whose override has no
  saved shortcut; copy `TriggerKind`/`Buttons` and `DisplayName` into its
  override; clear the legacy fields.
- If a TV exists but all TVs already have shortcuts, clear the legacy fields
  (new data wins).
- If no TV is currently connected, leave the legacy fields in place and retry
  on startup, device-change rescan, and Settings open. Once migrated, save.

### Wiring (`TrayApplicationContext.cs`)

- Subscribe to `SwitchTriggered(path)` and call
  `_switcher.ToggleFromJoystick(path)` when not busy.
- Run migration after loading settings and after device-change rescans; update
  `JoystickWatcher.CurrentSettings`.
- Keep `SettingsForm` events and context reload-on-close behavior.

## Testing

- Unit tests for `DisplaySwitchPlanner.Resolve`:
  - monitor + TV A available, trigger A → TV A
  - on TV A, trigger A → monitor
  - on TV A, TV B available, trigger B → TV B
  - on TV A, TV B not connected, trigger B → monitor
  - on monitor, TV B not connected, trigger B → stay/unavailable
  - primary display resolves as TV and no display resolves as Monitor →
    stay/error (never treat TV as monitor)
  - on TV A, trigger A, no monitor available → stay/error
- Unit tests for `ShortcutRules`: chord order-insensitive equivalence,
  sequence order-sensitive equivalence, one-button Chord/Sequence conflict,
  multi-button chord/sequence non-conflict, conflict against mouse shortcut,
  and runtime suppression of conflicting TV shortcuts.
- Existing AudioService tests must keep passing.
- Manual: build Release, run tests, launch app, open Settings, record/verify
  per-TV blocks, trigger monitor↔TV switch on the available TV; unit tests
  cover multi-TV paths not physically connected on this machine.

## Builder Calls

- UI layout specifics (exact panel style, spacing, scroll threshold) are left
  to the implementer within the constraints above.
- Status message wording for unavailable targets is left to the implementer;
  it must be visible in the existing status/balloon mechanism.
- Exact helper/file split (`DisplaySwitchPlanner`, `ShortcutRules`, migration
  helper) is left to the implementer, but planner and conflict rules must be
  pure/testable.
