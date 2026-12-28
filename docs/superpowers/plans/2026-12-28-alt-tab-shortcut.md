# Alt+Tab Shortcut Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a configurable controller shortcut that opens and holds Windows Alt+Tab, then releases Alt after any subsequent controller button click.

**Architecture:** `AppSettings` stores the Alt+Tab trigger kind and buttons. `JoystickWatcher` evaluates the shortcut with the existing chord/sequence engine and raises events for opening and for releasing after any button click. `AltTabService` owns keyboard output via `SendInputInterop`. Settings gets a new card and `ShortcutRules` treats the Alt+Tab binding as a conflict target.

**Tech Stack:** .NET 10 WinForms, C#, `Vortice.DirectInput`, `SendInput`, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-28-alt-tab-shortcut-design.md`

## Global Constraints

- Existing mouse shortcut is evaluated first; display switching and mouse mode continue to work concurrently.
- Recording uses existing `TriggerKind` (Chord/Sequence) and `BindingCaptured` flow.
- Empty Alt+Tab buttons means disabled.
- Alt is held with `VK_LMENU`; each open sends `VK_LMENU` down + `VK_TAB` down/up.
- Release of the opening chord's buttons is ignored; the next button press after the opening buttons are released arms closing, and releasing that button closes Alt+Tab.
- On app exit while active, send `VK_LMENU` up.
- Old `settings.json` files must deserialize with Alt+Tab disabled.

## Review Focus

- Opening chord released immediately: switcher must stay open until a new press and release.
- Any controller button, including mouse click buttons, releases Alt after release.
- Alt stuck down if app exits or shortcut fires repeatedly while active.
- Conflicting Alt+Tab shortcut with a TV/mouse shortcut is rejected at record time and flagged/suppressed at runtime.
- Alt+Tab shortcut does not fire while another shortcut/conflict owns the exact same buttons.

---

### Task 1: Alt+Tab model, keyboard output, and service

**Files:**
- Modify: `Models/AppSettings.cs`
- Modify: `Models/RecordTarget.cs`
- Modify: `Native/SendInputInterop.cs`
- Create: `Services/AltTabService.cs`
- Test: `MonitorTVSwitcher.Tests/AltTabServiceTests.cs`

**Interfaces:**
- Produces:
  - `AppSettings.AltTabTriggerKind` (`TriggerKind`, default `Chord`), `AppSettings.AltTabButtons` (`List<int>`, default `[]`).
  - `RecordTarget.AltTab`.
  - `SendInputInterop.AltDown()`, `SendInputInterop.AltUp()`, `SendInputInterop.TapTab()`.
  - `AltTabService(Action onOpen, Action onClose)` with `bool IsActive`, `void Open()`, `void Close()`.

- [ ] **Step 1: Write failing tests** in `AltTabServiceTests.cs`:
  - `Open_sends_alt_tab_and_marks_active`: `Open()` invokes open once, `IsActive == true`.
  - `Open_while_active_does_not_send_again`: second `Open()` invokes open once total.
  - `Close_sends_alt_up_and_marks_inactive`: `Open()` then `Close()` invokes close once, `IsActive == false`.
  - `Close_when_inactive_does_nothing`: `Close()` without `Open()` does not invoke close.
- [ ] **Step 2: Run tests to confirm failure.**
- [ ] **Step 3: Implement model fields, enum value, keyboard `SendInput` (keyboard `INPUT` struct with `KEYBDINPUT`, `KEYEVENTF_KEYUP`), and `AltTabService`.**
- [ ] **Step 4: Run tests to confirm pass.**
- [ ] **Step 5: Commit.**

### Task 2: Matching and events in `JoystickWatcher`

**Files:**
- Modify: `Services/JoystickWatcher.cs`
- Modify: `MonitorTVSwitcher.Tests/JoystickWatcherTests.cs`

**Interfaces:**
- Produces:
  - `JoystickWatcher.AltTabTriggered` (`event Action?`), `JoystickWatcher.AltTabCloseRequested` (`event Action?`), `JoystickWatcher.AltTabCancelRequested` (`event Action?`).
  - `JoystickWatcher.SetAltTabActive(bool active)`.
  - Pure helper `internal static bool ShouldCloseAltTab(bool[] pressed, bool[] previous, ref bool armed)`:
    when `armed` is false, return false and set `armed = true` once no button is down; when `armed` is true and a button transitions down, remember it; when that button transitions up, return true and reset.

- [ ] **Step 1: Write failing tests** in `JoystickWatcherTests.cs`:
  - `AltTab_close_waits_for_new_press_then_release`: after opening chord released (no buttons), pressing and releasing button 3 returns true once.
  - `AltTab_close_ignores_initial_held_buttons`: if buttons are still held when activated, no close until all released and a new press/release happens.
  - `AltTab_close_handles_any_button`: works for click-button indices too.
- [ ] **Step 2: Run tests to confirm failure.**
- [ ] **Step 3: Implement matching**:
  - Per poll, evaluate Alt+Tab shortcut (if `AltTabButtons` non-empty) before mouse/display shortcuts, with its own chord/sequence state and strict-superset rule.
  - On fire call `AltTabTriggered` and mark Alt+Tab active.
  - While Alt+Tab active, ignore display/mouse shortcuts? No: keep them working, but run `ShouldCloseAltTab` on raw snapshots; when it returns true raise `AltTabCloseRequested` and deactivate. When recording/busy or cancel, raise `AltTabCancelRequested` if active.
  - Skip Alt+Tab shortcut evaluation while recording or busy (existing structure).
- [ ] **Step 4: Run tests to confirm pass.**
- [ ] **Step 5: Commit.**

### Task 3: Conflict rules and settings UI

**Files:**
- Modify: `Services/ShortcutRules.cs`
- Modify: `Forms/SettingsForm.cs`
- Test: `MonitorTVSwitcher.Tests/ShortcutRulesTests.cs`

**Interfaces:**
- Produces:
  - `ShortcutRules.FindConflict` includes `AppSettings.AltTabTriggerKind/AltTabButtons` with label `"Alt+Tab"`.
  - `ShortcutRules.GetSwitchShortcuts` marks TV shortcuts conflicting with Alt+Tab.
  - `ShortcutRules.HasStrictSupersetChord` includes Alt+Tab chord.
  - `SettingsForm` Alt+Tab card with radios, binding label, record button.

- [ ] **Step 1: Write failing tests** for conflict against Alt+Tab (TV and mouse), TV flagged against Alt+Tab, and strict-superset detection.
- [ ] **Step 2: Run tests to confirm failure.**
- [ ] **Step 3: Implement conflict rules and UI**:
  - Add card "Alt+Tab" with subtitle explaining it opens Windows Alt+Tab and stays open; any controller button click closes it.
  - Radio buttons set `AltTabTriggerKind`; binding uses `SetBindingValue`; record uses `RecordTarget.AltTab`; `ApplyCapturedBinding` sets `AltTabButtons` and checks conflict `excludeMouse: true` plus TV/alt-tab; conflicts against both TV and mouse reported.
  - Include Alt+Tab in conflict checks when capturing TV/mouse shortcuts.
  - Add `AltTab` handling in recording prompt/labels and `RefreshBindingLabels`.
- [ ] **Step 4: Run tests to confirm pass.**
- [ ] **Step 5: Commit.**

### Task 4: Wire `AltTabService` into `TrayApplicationContext`

**Files:**
- Modify: `TrayApplicationContext.cs`

**Interfaces:**
- Consumes: `AltTabService`, `JoystickWatcher.AltTabTriggered/AltTabCloseRequested/AltTabCancelRequested`, `SetAltTabActive`.

- [ ] **Step 1: Wire events**: create `AltTabService(onOpen: () => SendInputInterop.AltDown then TapTab? ...)`; actually service callbacks send keyboard.
  - On `AltTabTriggered`: `_altTab.Open(); _joystick.SetAltTabActive(true);`.
  - On `AltTabCloseRequested`/`AltTabCancelRequested`: `_altTab.Close(); _joystick.SetAltTabActive(false);`.
  - On dispose: `_altTab.Close();`.
- [ ] **Step 2: Build and run full test suite.**
- [ ] **Step 3: Commit.**

### Task 5: Verification and manual launch

- [ ] **Step 1:** `dotnet test MonitorTVSwitcher.Tests\MonitorTVSwitcher.Tests.csproj`
- [ ] **Step 2:** `dotnet build MonitorTVSwitcher.slnx -c Release`
- [ ] **Step 3:** Restart app for manual verification.
