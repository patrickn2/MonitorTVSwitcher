# Alt+Tab Shortcut — Design

## Intent

Let the user open the Windows Alt+Tab switcher from the controller and keep it
open while choosing a window with the controller. The app does not need to
implement window navigation; Windows handles that once Alt+Tab is held open.

## Behavior

- A dedicated configurable shortcut (Chord or Sequence, recorded like the mouse
  shortcut) opens Windows Alt+Tab.
- Pressing the shortcut sends Alt down and taps Tab. Alt stays down so the
  Windows switcher remains visible.
- While the switcher is open, releasing Alt does not depend on configured
  click buttons: any controller button pressed and then released releases Alt
  right after that button's release. The switch confirms the selected window
  (or restores the selection after a click).
- Moving an analog stick while the switcher is open does not release Alt;
  stick-direction virtual buttons are ignored by the close watcher, so the
  stick can move the Windows selection without closing the switcher.
- The release of the buttons used to open the switcher is ignored, so
  letting go of the opening chord does not close it.
- If the app exits while Alt is held, it releases Alt.

## Non-goals

- Controlling Alt+Tab navigation or drawing an overlay.
- Joystick/button navigation inside the Windows switcher (Windows already
  handles selection).

## Approaches

1. **Dedicated Alt+Tab shortcut in Settings (chosen).** Add `AltTabTriggerKind`
   and `AltTabButtons` to `AppSettings`, a recording target, and a Settings
   card. Fits the existing mouse-shortcut pattern and lets the user pick any
   chord or sequence.
2. **Reuse the mouse shortcut as modifier.** Hold the mouse toggle while
   pressing Tab; rejected because it overloads an existing toggle and mixes
   unrelated actions.
3. **Fixed hard-coded button.** No Settings entry; rejected because controller
   layouts differ and every other action is configurable.

## Design

- **Model:** `AppSettings.AltTabTriggerKind` (default `Chord`) and
  `AppSettings.AltTabButtons` (default empty). Empty means disabled.
- **Input:** add keyboard `SendInput` support (`VK_LMENU` / `VK_TAB`) to
  `SendInputInterop`.
- **State service:** `AltTabService` owns `IsActive` and sends
  AltDown+Tab (open) and AltUp (close). Input actions are injectable so the
  state machine is unit-testable.
- **Matching:** `JoystickWatcher` evaluates the Alt+Tab shortcut alongside the
  mouse shortcut and display shortcuts, using the same chord/sequence engine
  and exact-chord/superset protection. It raises an event when the shortcut
  fires. While the switcher is open, it watches controller button presses; the
  first new button press (after the opening buttons are released) arms a
  release, and releasing that button raises an event to release Alt.
- **Wiring:** `TrayApplicationContext` opens `AltTabService` on the shortcut
  event, closes it on the any-button release event, and closes it on exit.
- **Conflicts:** `ShortcutRules` treats the Alt+Tab shortcut like the mouse
  shortcut: it conflicts with any equivalent TV or mouse binding; TV shortcuts
  conflicting with it are suppressed and flagged. Recording any shortcut checks
  against it.
- **Settings:** a new "Alt+Tab" card with Combination/Sequence radios, the
  binding label (button names bold, prefix normal), and a record/stop button.
  Save/load uses the existing `SettingsStore` JSON format with defaults for old
  files.
- **Tests:** unit tests for `AltTabService` open/close, the any-button release
  matching logic, shortcut conflict rules including Alt+Tab, and existing suite
  must stay green.

## Builder Calls

- Card placement/order and exact wording of the subtitle/status messages.
- Releasing Alt on button release (after the press/release completes) rather
  than on press, so the action finishes while the switcher is still open.
