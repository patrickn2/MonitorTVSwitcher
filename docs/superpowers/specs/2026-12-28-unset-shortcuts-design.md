# Unset Shortcuts — Design

## Intent

Let the user remove a recorded shortcut or click button from Settings without
having to record a different one. This lets a controller binding be disabled
while keeping the rest of the app's configuration intact.

## Behavior

- Every recorded binding in Settings gets a small **Clear** icon button next
  to its record button:
  - Each TV display shortcut
  - Mouse toggle shortcut
  - Alt+Tab shortcut
  - Left click button
  - Right click button
- Clear is disabled when that binding is empty (`(not set)`) and enabled when
  a binding exists.
- Clicking Clear:
  - Cancels any recording currently in progress.
  - Removes only that binding's buttons/indices.
  - Keeps Combination/Sequence selection unchanged.
  - Saves immediately and refreshes labels, conflict warnings, and display
    blocks.
- An unset TV/mouse/Alt+Tab shortcut no longer triggers and no longer causes
  conflicts.
- An unset left/right click button simply does not click while mouse mode is
  on; the stick and the other click still work. Mouse mode itself is unchanged.
- Existing `FormatButton`, `IsButtonDown`, and `WithoutClickButtons` already
  treat a negative click index as not set, so click buttons use `-1` for
  unset.

## Non-goals

- Resetting all shortcuts at once.
- Changing trigger kind, mouse speed, display roles, or sound settings.
- Adding confirmation dialogs for clearing (the record button can re-record a
  binding immediately).

## Approaches

1. **Per-binding Clear icon button next to Record (chosen).** Matches the
   existing icon-button style, is discoverable in the same row as the binding,
   and lets the user clear one shortcut independently. Rejected alternatives:
2. **Right-click or context menu on Record.** Hidden discoverability and
   awkward to use with a controller-friendly UI.
3. **Single "Clear all shortcuts" button.** Too destructive and does not let
   the user remove one shortcut.

## Design

- **Binding helper:** add `ShortcutSettings` helpers to determine whether a
  binding exists and clear a binding for a `RecordTarget` (and optional display
  path), updating `AppSettings` fields. TV clear keeps `TriggerKind` and sets
  `Buttons = []`; mouse/Alt+Tab clear empty their button lists; click clear
  sets the click index to `-1`.
- **Settings UI:** add an `×` icon button (`DrawClearIcon`) beside every record
  button:
  - `CreateFieldActionRow` gains an optional clear button so Mouse toggle and
    Alt+Tab rows show record + clear side by side.
  - TV shortcut blocks add a clear button in the header row next to record.
  - Click tiles add a clear button next to record.
- **State:** Clear buttons are enabled only when their binding exists; the
  state refreshes with the existing binding-label refreshes and after TV block
  rebuilds.
- **Click handling:** clearing cancels active recording, calls the binding
  helper, saves, and refreshes the UI. TV clears rebuild the switch blocks so
  offline-TVs with cleared shortcuts disappear and warnings update.
- **Tests:** unit tests for `ShortcutSettings` clear/has-binding behavior for
  every target, including conflict removal and `-1` click indices.
