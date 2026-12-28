# Unset Shortcuts Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the user clear any recorded shortcut or click button from Settings via a per-binding Clear (×) button.

**Architecture:** Add a small `ShortcutSettings` helper that reports whether a binding exists and clears one binding on `AppSettings`. Wire Clear icon buttons beside every record button in `SettingsForm`, refreshing labels, clear-button states, and TV blocks after saving.

**Tech Stack:** .NET 10 WinForms, C#, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-28-unset-shortcuts-design.md`

## Global Constraints

- Clear cancels any active recording first.
- Clear removes only the selected binding; keep `TriggerKind`, mouse speed, display roles, and sound settings unchanged.
- TV clear sets `Buttons = []` and keeps `TriggerKind`.
- Mouse and Alt+Tab clear replace the button list with an empty list.
- Click clear sets `MouseLeftButton` / `MouseRightButton` to `-1`.
- Clear is disabled when that binding is empty.
- Saving goes through the existing `Save()` path so `SettingsStore` and `_joystick.CurrentSettings` update immediately.

## Review Focus

- Clearing an offline TV with a shortcut removes its block; clearing a connected TV keeps its block and shows `(not set)`.
- Clearing a shortcut resolves conflict warnings shown on other shortcut blocks.
- Clearing one click button leaves the other click and the stick working.
- Clearing while recording cancels the recording without capturing stale buttons.
- Clear on an already-empty binding is not clickable; clearing an unknown display path is a no-op.

---

### Task 1: Binding clear/has-binding helper

**Files:**
- Create: `Services/ShortcutSettings.cs`
- Test: `MonitorTVSwitcher.Tests/ShortcutSettingsTests.cs`

**Interfaces:**
- Produces:
  - `ShortcutSettings.HasBinding(AppSettings settings, RecordTarget target, string? displayPath = null) -> bool`
  - `ShortcutSettings.Clear(AppSettings settings, RecordTarget target, string? displayPath = null) -> void`

- [ ] **Step 1: Write failing tests** in `ShortcutSettingsTests.cs`:
  - `HasBinding_reports_configured_and_empty_bindings`: true for `MouseButtons = [2, 3]`, false after clear; true for `AltTabButtons = [4]`, false after clear; true/false for display; true for click `>= 0`, false for `-1`.
  - `Clear_mouse_empties_buttons_and_removes_conflict`: set mouse `[2, 3]` and display `[3, 2]`; clear Mouse; assert `MouseButtons` empty and `ShortcutRules.FindConflict(settings, TriggerKind.Chord, [3, 2])` is null.
  - `Clear_alt_tab_empties_buttons_and_removes_conflict`: set AltTab `[4, 5]`; clear AltTab; assert empty and no `"Alt+Tab"` conflict.
  - `Clear_display_preserves_trigger_kind_and_drops_shortcut`: display `TriggerKind.Sequence`, `Buttons = [2, 3]`; clear display; assert `TriggerKind == Sequence`, `Buttons` empty, and `ShortcutRules.GetSwitchShortcuts(settings)` empty.
  - `Clear_clicks_sets_negative_and_keeps_other_click`: `MouseLeftButton = 0`, `MouseRightButton = 1`; clear LeftClick; assert `-1` and right stays `1`; clear RightClick; assert both `-1`.
  - `Clear_display_with_unknown_path_does_nothing`: settings has no matching display; clear display path; assert `Displays` unchanged/empty.
- [ ] **Step 2: Run tests to confirm failure.**
  Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj --filter FullyQualifiedName~ShortcutSettingsTests --no-restore`
  Expected: FAIL with missing `ShortcutSettings`.
- [ ] **Step 3: Implement `ShortcutSettings`** using `RecordTarget` switch; `HasBinding` uses `Count > 0` for lists and `>= 0` for clicks; `Clear` finds existing display override by `DevicePath` (case-insensitive) and does nothing when absent.
- [ ] **Step 4: Run tests to confirm pass.**
- [ ] **Step 5: Commit** helper, tests, spec, and plan.

### Task 2: Clear buttons in Settings UI

**Files:**
- Modify: `Forms/SettingsForm.cs`

**Interfaces:**
- Consumes: `ShortcutSettings.HasBinding` and `ShortcutSettings.Clear`.
- Produces: `DrawClearIcon`, `CreateClearButton`, `ClearBinding`, `UpdateClearButtons`, and six clear buttons (4 fixed + per-TV).

- [ ] **Step 1: Add fields and create buttons** in constructor:
  - `_mouseClearButton = CreateClearButton("Clear mouse shortcut");`
  - `_altTabClearButton = CreateClearButton("Clear Alt+Tab shortcut");`
  - `_leftClickClearButton = CreateClearButton("Clear left click button");`
  - `_rightClickClearButton = CreateClearButton("Clear right click button");`
  - `CreateClearButton(string tooltip) => CreateIconButton(tooltip, DrawClearIcon, 34);`
  - `DrawClearIcon` draws a diagonal cross with round caps, using button color.
- [ ] **Step 2: Lay out clear buttons**:
  - Change `CreateFieldActionRow(Label label, Button record, Button clear)` to 4 columns (prefix, label, record, clear); update Mouse and Alt+Tab call sites; record margin right 6, clear margin empty.
  - Change `BuildClickTile(string caption, Label value, Button record, Button clear)` action line to 3 columns (value, record, clear); update Left/Right call sites.
  - In `RebuildSwitchBlocks`: TV block `ColumnCount = 3`; add clear in header col 2 next to record col 1; span kindRow/bindingLine/warning across 3 columns; create `Clear` button with `"Clear shortcut for {label}"`; set initial `Enabled = ShortcutSettings.HasBinding(...)`; store in `TvShortcutControls`.
- [ ] **Step 3: Wire click handlers** to `ClearBinding(target[, path])`:
  - If recording, `CancelRecord()` and `ResetRecordButtons()`.
  - Call `ShortcutSettings.Clear`, `Save()`, then `RebuildSwitchBlocks()` for displays or `RefreshBindingLabels()` for others.
- [ ] **Step 4: Refresh clear states**:
  - `UpdateClearButtons()` sets `Enabled` from `ShortcutSettings.HasBinding` for the four fixed bindings and calls it from `RefreshBindingLabels()`.
  - In `RefreshBindingLabels`, update each TV `controls.Clear.Enabled`.
- [ ] **Step 5: Build and run tests.**
  Run: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj --no-restore`
  Expected: PASS.
- [ ] **Step 6: Commit** UI changes.

### Task 3: Verification and launch

- [ ] **Step 1:** Run full test suite: `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj --no-restore` → PASS.
- [ ] **Step 2:** Stop running app, build Release: `dotnet build MonitorTVSwitcher.slnx -c Release` → 0 errors.
- [ ] **Step 3:** Relaunch `bin\Release\net10.0-windows\MonitorTVSwitcher.exe` and confirm process responsive.
