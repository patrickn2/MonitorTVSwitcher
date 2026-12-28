# Multiple TV Switch Shortcuts Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give every TV its own gamepad shortcut so the user can jump from the monitor to any TV, between TVs, and back to the monitor when that TV is pressed again or unavailable.

**Architecture:** Store each TV's trigger kind and buttons on its `DisplayOverride` (keyed by `DevicePath`). Pure helpers (`ShortcutRules`, `DisplaySwitchPlanner`, `ShortcutMigration`) own conflict detection, target selection, and v1.1 migration so they are unit-testable. `JoystickWatcher` evaluates all configured TV shortcuts independently and raises `SwitchTriggered(devicePath)`; `SettingsForm` renders one recordable block per TV.

**Tech Stack:** .NET 10 WinForms, C#, `Vortice.DirectInput`, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-28-multi-tv-shortcuts-design.md`

## Global Constraints

- Keep existing behavior: mouse shortcut is evaluated first; display switches work in mouse mode with left/right click buttons filtered out via `WithoutClickButtons`.
- `ChordReleaseGraceMs = 300`, `SequenceTimeoutMs = 800`, poll interval 10 ms, background async rescan — do not regress these.
- Switching reuses `DisplayService.SetExclusive`, mode/HDR, and audio pipeline with `LastMonitorPlaybackDeviceId`.
- Existing v1.1 `settings.json` (`AppSettings.TriggerKind` + `AppSettings.Buttons`) must migrate without losing the binding.
- Settings JSON uses camelCase + string enums; new fields must deserialize with defaults on old files.
- Return monitor must resolve as `DisplayRole.Monitor` (prefer `IsPrimary`); never fall back to a TV.
- Duplicate conflict equivalence: two sequences conflict only when ordered lists match; two chords conflict when they use the same button set; a chord and a sequence only conflict when both are a single button on the same button. Mouse conflict label is `"Mouse control"`.
- No new NuGet packages.

## Review Focus

- **Unavailable TV while on another TV:** pressing TV B's shortcut on TV A when TV B is not enumerated must switch to the monitor (Task 2 planner test).
- **No Monitor resolved (primary is a TV):** pressing the current TV's shortcut must stay and report no monitor, never select a TV as the return target (Task 2 planner test).
- **Duplicate saved shortcuts after manual edit/migration:** both conflicting TV shortcuts must be suppressed and flagged, never fire (Task 1 `GetSwitchShortcuts` tests + Task 4 skip logic).
- **Upgrade with no TV connected:** legacy shortcut must survive in legacy fields until a TV appears, then migrate exactly once (Task 3 tests + Task 5 calls).
- **Cross-kind collision:** only a one-button Chord vs Sequence on the same button conflicts; multi-button chords and sequences can share buttons (Task 1 tests).

---

### Task 1: Per-display shortcut model and `ShortcutRules`

**Files:**
- Modify: `Models/DisplayOverride.cs`
- Create: `Services/ShortcutRules.cs`
- Test: `MonitorTVSwitcher.Tests/ShortcutRulesTests.cs`

**Interfaces:**
- Produces:
  - `DisplayOverride` adds `string? DisplayName`, `TriggerKind TriggerKind = TriggerKind.Chord`, `List<int> Buttons = []`.
  - `internal sealed record SwitchShortcut(string DevicePath, TriggerKind Kind, IReadOnlyList<int> Buttons, string Label, string? ConflictWith);`
  - `internal static class ShortcutRules`:
    - `bool AreEquivalent(TriggerKind kindA, IReadOnlyList<int> a, TriggerKind kindB, IReadOnlyList<int> b)`
    - `string? FindConflict(AppSettings settings, TriggerKind kind, IReadOnlyList<int> buttons, string? excludeDisplayPath = null, bool excludeMouse = false)`
    - `IReadOnlyList<SwitchShortcut> GetSwitchShortcuts(AppSettings settings)`
    - `string GetDisplayLabel(DisplayOverride display)`

- [ ] **Step 1: Write failing tests** in `MonitorTVSwitcher.Tests/ShortcutRulesTests.cs`

```csharp
[Fact] public void AreEquivalent_chord_ignores_order()
    // Chord [4,5] vs [5,4] => true
[Fact] public void AreEquivalent_sequences_respects_order()
    // Sequence [4,5] vs [5,4] => false
[Fact] public void AreEquivalent_one_button_chord_and_sequence_conflict()
    // Chord [4] vs Sequence [4] => true
[Fact] public void AreEquivalent_multi_button_chord_and_sequence_do_not_conflict()
    // Chord [4,5] vs Sequence [4,5] and [5,4] => true
[Fact] public void AreEquivalent_returns_false_for_empty_bindings()
[Fact] public void FindConflict_finds_other_tv_shortcut_by_label()
[Fact] public void FindConflict_finds_mouse_shortcut_as_Mouse_control()
[Fact] public void FindConflict_skips_excluded_display_and_ignores_self()
[Fact] public void GetSwitchShortcuts_ignores_empty_bindings_and_uses_display_name()
[Fact] public void GetSwitchShortcuts_flags_both_duplicate_tvs()
[Fact] public void GetSwitchShortcuts_flags_tv_conflicting_with_mouse_shortcut()
```

- [ ] **Step 2: Run tests to confirm failure**

Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release`
Expected: FAIL (missing `ShortcutRules` / new properties).

- [ ] **Step 3: Implement model fields and `ShortcutRules`**

`AreEquivalent`:
- Return `false` if either list is empty.
- If both are `TriggerKind.Sequence`, compare with `a.SequenceEqual(b)` (ordered).
- Otherwise compare distinct sets: `a.Distinct().ToHashSet().SetEquals(b.Distinct())`.

`FindConflict`: iterate `settings.Displays` where `Buttons.Count > 0`; skip path equal `excludeDisplayPath` (OrdinalIgnoreCase); if equivalent return `GetDisplayLabel(display)`. If `!excludeMouse` and `settings.MouseButtons.Count > 0` and equivalent with `settings.MouseTriggerKind` return `"Mouse control"`. Return `null`.

`GetDisplayLabel`: `!string.IsNullOrWhiteSpace(display.DisplayName) ? display.DisplayName! : "TV"`.

`GetSwitchShortcuts`: for each override with `Buttons.Count > 0`, compute:
- other TV conflict via `FindConflict(settings, display.TriggerKind, display.Buttons, excludeDisplayPath: display.DevicePath, excludeMouse: true)`; if non-null use it;
- else mouse conflict via `FindConflict(settings, display.TriggerKind, display.Buttons, excludeDisplayPath: display.DevicePath, excludeMouse: false)` (returns `"Mouse control"`).
Return record with `DevicePath`, `Kind = display.TriggerKind`, `Buttons = display.Buttons.ToList()`, `Label = GetDisplayLabel(display)`, `ConflictWith`.

- [ ] **Step 4: Run tests to confirm pass**

Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release`
Expected: ALL PASS.

- [ ] **Step 5: Commit**

`git add Models/DisplayOverride.cs Services/ShortcutRules.cs MonitorTVSwitcher.Tests/ShortcutRulesTests.cs && git commit -m "Add per-display shortcut model and conflict rules"`

---

### Task 2: Target planner and switching service

**Files:**
- Create: `Services/DisplaySwitchPlanner.cs`
- Modify: `Services/DisplaySwitchService.cs`
- Test: `MonitorTVSwitcher.Tests/DisplaySwitchPlannerTests.cs`

**Interfaces:**
- Produces:
  - `internal enum SwitchDecisionKind { Switch, Stay }`
  - `internal sealed record SwitchDecision(SwitchDecisionKind Kind, DisplayInfo? Target, string Status);`
  - `internal static class DisplaySwitchPlanner`:
    - `SwitchDecision Resolve(IReadOnlyList<DisplayInfo> displays, DisplayInfo? current, AppSettings settings, string targetDevicePath)`
    - `DisplayInfo? FindMonitor(IReadOnlyList<DisplayInfo> displays, AppSettings settings)`
  - `DisplaySwitchService.ToggleFromJoystick(string targetDevicePath)` (replaces parameterless method).

- [ ] **Step 1: Write failing planner tests** in `MonitorTVSwitcher.Tests/DisplaySwitchPlannerTests.cs`

Use a helper `Display(path, name, isActive, isPrimary)` with `OutputTechnology.Hdmi`, `IsAvailable = true`; mark TV roles via `settings.Displays` overrides or TV names.

```csharp
[Fact] public void Resolve_monitor_to_available_tv_switches_to_tv()
[Fact] public void Resolve_same_tv_returns_to_monitor()
[Fact] public void Resolve_other_tv_target_available_switches_to_target_tv()
[Fact] public void Resolve_unavailable_target_on_tv_returns_to_monitor()
[Fact] public void Resolve_unavailable_target_on_monitor_stays_with_not_connected()
[Fact] public void Resolve_does_not_use_tv_as_monitor_when_no_monitor_resolved()
[Fact] public void FindMonitor_prefers_primary_when_multiple_monitors()
```

Assertions:
- Switch cases: `decision.Kind == SwitchDecisionKind.Switch` and `decision.Target!.DevicePath == expected`.
- Unavailable on monitor: `Kind == Stay`, `Target == null`, `Status == "The selected TV is not connected."`.
- No monitor: current is TV A, target TV A, another display is primary TV B → `Kind == Stay`, `Target == null`, `Status == "No monitor display is available."`.

- [ ] **Step 2: Run tests to confirm failure**

Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release`
Expected: FAIL (type missing).

- [ ] **Step 3: Implement `DisplaySwitchPlanner`**

`FindMonitor`: `displays.Where(d => DisplayClassifier.Resolve(d, settings) == DisplayRole.Monitor).OrderByDescending(d => d.IsPrimary).FirstOrDefault()`.

`Resolve`:
```csharp
var target = displays.FirstOrDefault(d =>
    string.Equals(d.DevicePath, targetDevicePath, StringComparison.OrdinalIgnoreCase));
var monitor = FindMonitor(displays, settings);
if (target is not null)
{
    if (current is not null && string.Equals(current.DevicePath, target.DevicePath, StringComparison.OrdinalIgnoreCase))
        return monitor is not null
            ? new SwitchDecision(SwitchDecisionKind.Switch, monitor, $"Switching to {monitor.MenuLabel}.")
            : new SwitchDecision(SwitchDecisionKind.Stay, null, "No monitor display is available.");
    return new SwitchDecision(SwitchDecisionKind.Switch, target, $"Switching to {target.MenuLabel}.");
}
bool currentIsMonitor = current is not null && DisplayClassifier.Resolve(current, settings) == DisplayRole.Monitor;
if (currentIsMonitor)
    return new SwitchDecision(SwitchDecisionKind.Stay, null, "The selected TV is not connected.");
if (monitor is not null)
    return new SwitchDecision(SwitchDecisionKind.Switch, monitor, $"Switching to {monitor.MenuLabel}.");
return new SwitchDecision(SwitchDecisionKind.Stay, null, "No monitor display is available.");
```

- [ ] **Step 4: Wire `DisplaySwitchService.ToggleFromJoystick(string targetDevicePath)`**

Replace `ToggleFromJoystick()` body with:
```csharp
var displays = DisplayService.Enumerate();
var current = DisplayService.GetCurrent(displays);
var settings = SettingsStore.Load();
var decision = DisplaySwitchPlanner.Resolve(displays, current, settings, targetDevicePath);
if (decision.Kind == SwitchDecisionKind.Switch && decision.Target is not null)
{
    AppLog.Write($"Joystick display toggle → {decision.Target.MenuLabel}");
    SwitchTo(decision.Target.DevicePath);
    return;
}
AppLog.Write($"Joystick display toggle ignored: {decision.Status}");
SetStatus(decision.Status);
```
Keep `SwitchTo`, `PerformSwitch`, audio/HDR code unchanged.

- [ ] **Step 5: Run tests to confirm pass**

Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release`
Expected: ALL PASS.

- [ ] **Step 6: Commit**

`git add Services/DisplaySwitchPlanner.cs Services/DisplaySwitchService.cs MonitorTVSwitcher.Tests/DisplaySwitchPlannerTests.cs && git commit -m "Add multi-TV target planner and switch wiring"`

---

### Task 3: Legacy shortcut migration

**Files:**
- Create: `Services/ShortcutMigration.cs`
- Test: `MonitorTVSwitcher.Tests/ShortcutMigrationTests.cs`

**Interfaces:**
- Produces: `internal static class ShortcutMigration { public static bool TryMigrateLegacy(AppSettings settings, IReadOnlyList<DisplayInfo> displays); }`

- [ ] **Step 1: Write failing migration tests**

```csharp
[Fact] public void TryMigrateLegacy_moves_v11_shortcut_to_first_tv_and_clears_legacy()
[Fact] public void TryMigrateLegacy_returns_false_and_keeps_legacy_when_no_tv_connected()
[Fact] public void TryMigrateLegacy_clears_legacy_when_tv_already_has_shortcut()
```
Assert migrated override gets `TriggerKind`, `Buttons`, `DisplayName = tv.MenuLabel`; `settings.Buttons` empty; `settings.TriggerKind == TriggerKind.Chord`; returns `true` only when it changed settings. No-TV case returns `false` and keeps `settings.Buttons`.

- [ ] **Step 2: Run tests to confirm failure**

Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release`
Expected: FAIL (type missing).

- [ ] **Step 3: Implement migration**

```csharp
if (settings.Buttons.Count == 0) return false;
var tvDisplays = displays.Where(d => DisplayClassifier.Resolve(d, settings) == DisplayRole.Tv).ToList();
if (tvDisplays.Count == 0) return false;
foreach (var tv in tvDisplays)
{
    var target = settings.GetOrCreateOverride(tv.DevicePath);
    if (target.Buttons.Count > 0) continue;
    target.TriggerKind = settings.TriggerKind;
    target.Buttons = settings.Buttons.ToList();
    target.DisplayName = tv.MenuLabel;
    break;
}
settings.Buttons = [];
settings.TriggerKind = TriggerKind.Chord;
return true;
```

- [ ] **Step 4: Run tests to confirm pass and commit**

Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release`
Expected: ALL PASS.
`git add Services/ShortcutMigration.cs MonitorTVSwitcher.Tests/ShortcutMigrationTests.cs && git commit -m "Add v1.1 shortcut migration helper"`

---

### Task 4: Per-TV watcher and Settings UI wiring

This task changes the watcher event contract, the Settings UI, and the tray subscription together so the app compiles and works end-to-end.

**Files:**
- Create: `Models/BindingCapturedEventArgs.cs`
- Modify: `Services/JoystickWatcher.cs`
- Modify: `Forms/SettingsForm.cs`
- Modify: `TrayApplicationContext.cs`

**Interfaces:**
- Produces:
  - `internal sealed record BindingCapturedEventArgs(IReadOnlyList<int> Buttons, RecordTarget Target, TriggerKind Kind, string? DisplayPath);`
  - `JoystickWatcher`:
    - `event Action<string>? SwitchTriggered` (replaces `event Action? Triggered`)
    - `event Action<BindingCapturedEventArgs>? BindingCaptured`
    - `string? RecordDisplayPath { get; private set; }`
    - `void BeginRecord(TriggerKind kind, RecordTarget target, string? displayPath = null)`
  - `TrayApplicationContext` calls `_switcher.ToggleFromJoystick(targetPath)` from `SwitchTriggered`.

- [ ] **Step 1: Add event args and update watcher recording flow**

- Create `Models/BindingCapturedEventArgs.cs`.
- In `BeginRecord`: set `RecordDisplayPath = target == RecordTarget.DisplaySwitch ? displayPath : null`.
- In `CancelRecord`: set `RecordDisplayPath = null`.
- In `StopRecord`: under `_gate` capture `buttons = _recordButtons.ToList()`, `Target = RecordTarget`, `Kind = RecordKind`, `DisplayPath = RecordDisplayPath`, set `IsRecording = false`; invoke `BindingCaptured?.Invoke(new BindingCapturedEventArgs(...))` outside lock.

- [ ] **Step 2: Replace single shortcut state with per-target state**

- Remove `_armed`, `_sequenceIndex`, `_lastSequenceAt`.
- Add nested `private sealed class ShortcutState { public bool Armed = true; public int SequenceIndex; public DateTime LastSequenceAt = DateTime.MinValue; }` and `Dictionary<string, ShortcutState> _shortcutStates = new(StringComparer.OrdinalIgnoreCase);`.
- Change `TryTrigger` to return `bool` with no `handler` parameter; `UpdateChord`/`UpdateSequence` return `bool` and do not invoke events.
- In `Poll()`:
  - Mouse: `bool mouseToggled = TryTrigger(settings.MouseButtons, settings.MouseTriggerKind, toggleSnapshots, ref _mouseArmed, ref _mouseSequenceIndex, ref _lastMouseSequenceAt);` if true invoke `MouseToggleRequested?.Invoke();`.
  - If mouse toggled, reset sequence state, store previous, return (as today).
  - Build `displaySnapshots` as today and call `var targetPath = EvaluateSwitchShortcuts(settings, displaySnapshots);` then if non-null invoke `SwitchTriggered?.Invoke(targetPath);` outside lock.
- `EvaluateSwitchShortcuts`:
  - `var shortcuts = ShortcutRules.GetSwitchShortcuts(settings);`
  - Under `_gate`: prune `_shortcutStates` keys not in active shortcut paths; iterate shortcuts in order; skip `shortcut.ConflictWith is not null`; get/create state; call `TryTrigger(shortcut.Buttons, shortcut.Kind, snapshots, ref state.Armed, ref state.SequenceIndex, ref state.LastSequenceAt)`; on true return `shortcut.DevicePath` (stop at first).
- `ResetSequence()` under lock: reset `_mouseSequenceIndex`, `_lastMouseSequenceAt`, and each existing state's `SequenceIndex`/`LastSequenceAt`; leave `Armed` values untouched.

- [ ] **Step 3: Replace Settings single switch fields with per-TV block controls**

In `Forms/SettingsForm.cs`:
- Remove fields `_chordRadio`, `_sequenceRadio`, `_bindingLabel`, `_recordButton`.
- Add:
  - `private readonly Dictionary<string, TvShortcutControls> _shortcutControls = new(StringComparer.OrdinalIgnoreCase);`
  - `private GroupBox _switchGroup = null!; private Panel _switchScroll = null!; private FlowLayoutPanel _switchLayout = null!;`
  - nested `private sealed class TvShortcutControls { public required string DevicePath { get; init; } public required RadioButton Chord { get; init; } public required RadioButton Sequence { get; init; } public required Label Binding { get; init; } public required Button Record { get; init; } public required Label Warning { get; init; } }`
- `BuildTriggerGroup()`: GroupBox `Text = "Monitor switch"`, `Dock = DockStyle.Top`, `Padding = new Padding(8)`, fixed `Height` (set by rebuild); inside `_switchScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true }` and `_switchLayout = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false }`; add layout to scroll, scroll to group.
- Remove legacy `_chordRadio`/`_sequenceRadio` event subscriptions in constructor and legacy trigger setup in `LoadValues`.
- Add `RebuildSwitchBlocks()`:
  - Entries = connected displays where `DisplayClassifier.Resolve(display, _settings) == DisplayRole.Tv`, followed by `_settings.Displays` overrides with `Buttons.Count > 0` and `Role != DisplayRole.Monitor` whose path is not connected.
  - Display label for connected = `display.MenuLabel`; offline = `ShortcutRules.GetDisplayLabel(override)`. Disambiguate duplicate labels by appending `" (" + (connected ? display.GdiDeviceName : "offline") + ")"`.
  - For each entry create `FlowLayoutPanel` (TopDown, AutoSize, WrapContents=false, Margin bottom 8) containing:
    - bold `Label` with TV name;
    - `Label Warning` (ForeColor `Color.Firebrick`, AutoSize, Visible only when `ShortcutRules.GetSwitchShortcuts(_settings)` reports `ConflictWith` for that path; Text `$"Shortcut conflicts with {conflict} — record a new one."`);
    - radio row (`FlowLayoutPanel` LeftToRight): Chord/Sequence radios checked from override `TriggerKind`; set `Checked` before subscribing `CheckedChanged`; on change set `mapping.TriggerKind`, call `Save()`, and update that block's binding label;
    - binding row (`FlowLayoutPanel` LeftToRight): `Label Binding` showing `FormatBinding(mapping.TriggerKind, mapping.Buttons)` and `Button Record` `"Record"` calling `ToggleRecord(RecordTarget.DisplaySwitch, path)`.
  - Store `TvShortcutControls` in `_shortcutControls`; clear it first.
  - If no entries add a label `"No TVs configured. Set a display role to TV."`.
  - Set `_switchGroup.Height = Math.Clamp(entryCount * 112 + 28, 84, 320);` so additional TVs scroll inside `_switchScroll`.
- `RebuildDisplayRows()`: set `mapping.DisplayName = display.MenuLabel;` for each connected display; call `RebuildSwitchBlocks()` before `Save()`.
- `RefreshBindingLabels()`: for each `_shortcutControls`, set `Binding.Text = FormatBinding(mapping.TriggerKind, mapping.Buttons)`; also update mouse/click labels as before. `ResetRecordButtons()` sets every TV block's `Record.Text = "Record"` plus the mouse/click buttons.

- [ ] **Step 4: Update recording, conflict handling, and role changes in Settings UI**

- `ToggleRecord(RecordTarget target, string? displayPath = null)`:
  - Same-recording check: `_joystick.IsRecording && _joystick.RecordTarget == target && (target != RecordTarget.DisplaySwitch || string.Equals(_joystick.RecordDisplayPath, displayPath, StringComparison.OrdinalIgnoreCase))` → `_joystick.StopRecord(); return;`.
  - Else cancel any recording, `ResetRecordButtons()`, `RefreshBindingLabels()`.
  - For `DisplaySwitch` with `displayPath`: look up block; kind = mapping.TriggerKind; button/label from block; prompt chord/sequence message; set button `"Stop"`, label prompt; `_joystick.BeginRecord(kind, target, displayPath)`.
  - Mouse/left/right keep existing control logic and use `BeginRecord(kind, target)`.
- `OnBindingCaptured(BindingCapturedEventArgs e)` → `BeginInvoke(() => ApplyCapturedBinding(e))`.
- `ApplyCapturedBinding`:
  - DisplaySwitch: ignore if `e.DisplayPath` null/not found. `var conflict = ShortcutRules.FindConflict(_settings, e.Kind, e.Buttons, excludeDisplayPath: e.DisplayPath, excludeMouse: false);` If conflict != null: `ResetRecordButtons(); RefreshBindingLabels();` then set that TV's `Binding.Text = $"Shortcut already used by {conflict}"`; return without saving. Else set mapping `TriggerKind = e.Kind`, `Buttons = e.Buttons.ToList()`; Save; `RebuildSwitchBlocks()`.
  - Mouse: conflict against TV shortcuts via `FindConflict(_settings, e.Kind, e.Buttons, excludeDisplayPath: null, excludeMouse: true)`; if conflict != null keep old mouse binding, reset/refresh labels, set `_mouseBindingLabel.Text = $"Shortcut already used by {conflict}"`, return. Else set `MouseTriggerKind`/`MouseButtons`.
  - LeftClick/RightClick: same single-button assignment as today.
  - After success: `ResetRecordButtons(); RefreshBindingLabels(); Save();`.
- `RoleChanged`: set `mapping.Role`; if new role is `DisplayRole.Monitor`: if recording that path cancel, clear `mapping.Buttons = []` and reset `mapping.TriggerKind = TriggerKind.Chord`, `ResetRecordButtons()`; Save; `RebuildSwitchBlocks()`.
- `HideSettings`: when cancelling recording call `ResetRecordButtons(); RefreshBindingLabels();`.

- [ ] **Step 5: Wire `TrayApplicationContext` trigger subscription**

Replace `_joystick.Triggered` subscription with:
```csharp
_joystick.SwitchTriggered += targetPath =>
{
    if (_switcher.IsBusy)
    {
        AppLog.Write("Joystick display toggle ignored: switch already in progress.");
        return;
    }
    _switcher.ToggleFromJoystick(targetPath);
};
```

- [ ] **Step 6: Build, test, and commit**

Run: `dotnet build MonitorTVSwitcher.slnx -c Release` (expect 0 warnings/errors) and `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release --no-build` (expect all pass).
Commit: `git add ... && git commit -m "Support per-TV switch shortcuts in watcher and settings"`

---

### Task 5: Migration wiring, docs, and verification

**Files:**
- Modify: `TrayApplicationContext.cs`
- Modify: `README.md`
- Update: `Assets/screenshot-settings-2.png` (recapture)

**Interfaces:**
- Consumes: `ShortcutMigration.TryMigrateLegacy`, `DisplayService.Enumerate`.

- [ ] **Step 1: Call migration from the tray context**

Add:
```csharp
private void TryMigrateLegacyShortcut()
{
    if (!ShortcutMigration.TryMigrateLegacy(_settings, DisplayService.Enumerate()))
    {
        return;
    }
    SettingsStore.Save(_settings);
    _joystick.CurrentSettings = _settings;
}
```
Call it:
- in constructor after `_switcher = new DisplaySwitchService(_joystick);` (before `_joystick.Start()`),
- in `_deviceDebounce.Tick` after `Stop()` and before `_joystick.Rescan()`,
- in `ShowSettings()` after `_settings = SettingsStore.Load();` and before assigning `_joystick.CurrentSettings`.

- [ ] **Step 2: Update README**

Replace the Monitor switch bullet with per-TV behavior, e.g.:
`- **Monitor switch** — record one shortcut per TV (combination or sequence). Pressing a TV's shortcut goes to that TV; pressing it again returns to the monitor. Pressing another TV's shortcut jumps to it when connected, or returns to the monitor when it is not.`
Update the mouse-mode sentence that says "display-switch shortcut" to "display-switch shortcuts" if needed. Ensure no stale "joystick shortcut" singular reference remains misleading.

- [ ] **Step 3: Build and verify app behavior**

Run `dotnet build MonitorTVSwitcher.slnx -c Release` and `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj -c Release --no-build`; both must pass.
Launch the Release exe:
- Confirm `%APPDATA%\MonitorTVSwitcher\settings.json` has legacy top-level `buttons` cleared and the TV override populated with `triggerKind`, `buttons`, `displayName` (the existing LG TV shortcut migrated).
- Open Settings (tray double-click) and confirm the "Monitor switch" group shows the TV block with its name, binding, and Record button; no duplicate-conflict warning.
- Confirm one display switch via the existing shortcut/tray menu still works if hardware is available; if a second TV is not connected, rely on unit tests for TV B paths.

- [ ] **Step 4: Recapture the Settings screenshot** (if UI changed enough to make the old one stale)

Use the same approach as before: temporarily add a `--show-settings` startup branch to `Program.cs`, launch, bring the window topmost/foreground, capture `CopyFromScreen`, crop to the visible window frame, save to `Assets/screenshot-settings-2.png`, then restore `Program.cs` exactly and rebuild/relaunch normally. Verify the screenshot shows the per-TV Monitor switch block.

- [ ] **Step 5: Commit docs and migration wiring**

`git add TrayApplicationContext.cs README.md Assets/screenshot-settings-2.png && git commit -m "Wire legacy shortcut migration and document per-TV shortcuts"`

---

## Self-Review Notes

- Spec coverage: per-display storage (Task 1), conflict rules/only-one-fire (Tasks 1+4), unavailable-target monitor fallback and no-TV-as-monitor (Task 2), role clearing (Task 4), migration retry (Tasks 3+5), settings per-TV UI (Task 4), README/screenshots (Task 5).
- All helper types/signatures used by later tasks are defined in earlier Interfaces blocks; watcher/Settings/tray changes are one atomic task so each commit builds.
