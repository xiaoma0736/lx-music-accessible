# Milestone 2 Accessibility Verification Checklist

This checklist is **required manual verification**, not evidence of compliance. Perform each check on the built M2 executable with the named tools and real content. Leave a checkbox unchecked when the expected result is not observed, and record the exact reproducers and screen-reader behavior as defects. Do not mark a check from source inspection alone.

## Preparation

1. Build and launch the executable as described in the project README.
2. Prepare a copy of a CUE document with at least two tracks and a separate copy that has an error (for example, invalid CUE syntax or a missing INDEX 01).
3. Prepare an editable album title and a selected track before each applicable workflow.
4. Record Windows version, Narrator/NVDA version, display scaling, high-contrast theme, and tool versions with the results.

## 1. Keyboard-only open / edit / save workflow

Exercise the complete workflow without touching the mouse:

- Launch the app, then open an existing CUE with `Alt+F`, `O`.
- Select a track and open its editor with `Tab`, arrow keys, and `Enter` on **Edit**, or `Track > Edit Selected`.
- Change a value, activate **OK**, save with `Ctrl+S`, and close/reopen to inspect the result.

- [ ] Expected: every dialog, field, command, confirmation, and error can be reached and operated from the keyboard; no step requires mouse, hover, or undiscoverable pointer interaction.
- [ ] Expected: operation status identifies the open, edit, and save result; the saved and reopened document contains the intended change.

## 2. Keyboard-only add / delete / move workflow

Using another disposable CUE copy:

- With focus in the Tracks list, add a track with `Insert` or `Track > Add Track`; complete the editor with keyboard only.
- Select the new track with keyboard and move it up/down with `Alt+Up` / `Alt+Down`.
- With focus in the Tracks list, delete it with `Delete` or `Track > Delete Selected`; answer the confirmation without a mouse.

- [ ] Expected: Add is available only when a valid FILE target exists, and disabled otherwise; disabled state and reason can be determined without relying on color.
- [ ] Expected: add, move, and delete completion changes the Tracks list, diagnostics, and status as applicable; focus remains usable after every action.
- [ ] Expected: Tracks-list `Delete` requires explicit confirmation, defaults safely to **No**, and canceled delete changes no document data.
- [ ] Expected: In editable album fields, `Insert` and `Delete` retain normal text-editing behavior.

## 3. Tab order and focus restoration

Starting from a fully open document:

- Press `Tab` repeatedly in both directions through the main controls.
- Repeat after opening and canceling Open, Save As, Track Editor, encoding, confirmation, error, and Keyboard Help dialogs.
- Trigger successful and failed operations, then inspect focus.

- [ ] Expected: focus follows task order - Current CUE, Current encoding, Album title, Album performer, Apply album info, Tracks, Edit, Add, Delete, Move Up, Move Down, Diagnostics, Operation status - with no hidden or inaccessible stops; the backup checkbox participates predictably at the start of form traversal.
- [ ] Expected: after each dialog and action, focus returns to the invoking control or another predictable enabled target such as the selected Tracks row; focus is never lost to the desktop, an invisible control, or an unrelated control.
- [ ] Expected: focus and selection are visibly and programmatically retained when lists and action buttons are refreshed.

## 4. Accessible names and list reading

Use Narrator and NVDA separately, then Inspect or Accessibility Insights:

- Read every main-window control, Track Editor control, encoding control, and button.
- Read Track and Diagnostics with at least one populated row and with an empty list.
- Navigate the Track columns: Track, Title, Performer, Start, Audio, Status; then Diagnostics columns: Severity, Code, Line, Message.

- [ ] Expected: controls expose short semantic names without redundant or missing control-type wording; paired labels identify their fields; menus expose their commands unambiguously.
- [ ] Expected: each list identifies itself as Tracks or Diagnostics, exposes its column headers, and reads populated rows cell-by-cell or as usable complete rows without requiring mouse exploration.
- [ ] Expected: empty Tracks states as **No tracks.**, and empty or populated Diagnostics expose explicit text such as **No diagnostics.** or a diagnostic count.

## 5. Error and status announcements

Use Narrator in one pass and NVDA in another:

- Trigger a recoverable operation error, a validation warning/error, a canceled save/open, a successful save, a completed edit/add/delete/move, and clean validation.
- Observe behavior immediately after the event, then navigate to **Operation status** and read it manually.
- Repeat one error while focus is in the Track Editor and one while focus is in the main Tracks list.

- [ ] Expected: the status text is text-based, concise, and does not rely on color alone; errors are explicitly prefixed **Error:** and include a next action.
- [ ] Expected: the screen reader exposes status changes without requiring unrelated navigation. If it does not, record the exact tools and contexts as an accessibility defect before release.
- [ ] Expected: modal error dialogs expose their operation, error message, next step, and focused/default button; dismissal returns usable focus.

## 6. Narrator manual checks

Repeat the open/edit/save and add/delete/move workflows with Narrator only.

- [ ] Expected: Narrator scan mode and object navigation can discover all controls, commands, lists, dialog text, status, and states needed to complete each workflow.
- [ ] Expected: Narrator announces control names, values, selected rows, disabled command states, dialog titles, and required confirmation choices accurately; defects are recorded rather than worked around silently.

## 7. NVDA manual checks

Repeat the same workflows with current NVDA only.

- [ ] Expected: NVDA object navigation, focus mode, and review cursor can discover the same controls, commands, lists, dialog text, status, and states.
- [ ] Expected: NVDA announces control names, values, selected rows, disabled states, dialog titles, and confirmation choices consistently and does not read ambiguous or unlabeled controls.

## 8. Alt / F10 menu navigation

Use keyboard only, with both a document open and no document open:

- Press `Alt`, then `F10`; test arrow navigation among File, Track, Diagnostics, and Help.
- Test `Alt+F`, `Alt+T`, `Alt+D`, and `Alt+H`; arrow through each menu and activate commands with `Enter`.
- Cancel menus with `Esc` and `Alt`, then verify focus.

- [ ] Expected: Alt and F10 activate the traditional menu bar; mnemonics, arrows, `Esc`, and `Enter` work consistently; commands enabled for the current state can activate and invalid commands are disabled.
- [ ] Expected: menu cancellation returns usable focus without invoking a command or changing the document.

## 9. High contrast and large text

For each check, restart or relaunch the app after changing the system setting:

- Enable Windows high contrast and inspect all windows, dialogs, lists, statuses, and disabled states.
- Return the theme, then test at least 200% display scaling or an equivalent enlarged system font.
- Repeat one save and one error-producing operation in both configurations.

- [ ] Expected: no required text, border, focus indicator, selection state, or control state is lost or distinguished only by color; no content is clipped or inaccessible at large text/scaling.
- [ ] Expected: status and error meaning remains available through text and accessible state, not color alone.

## 10. UIA Inspect and Accessibility Insights

Run Windows **Inspect** and **Accessibility Insights for Windows** against the launched app:

- Walk the main form, Track Editor, Encoding dialog, confirmation/error dialogs, and Keyboard Help.
- Record Name, ControlType, State, patterns, hierarchy, focus, selection, and any accessibility errors or warnings.
- Exercise populated and empty lists, enabled and disabled commands, success and error states.

- [ ] Expected: no unlabeled interactive controls, missing names, inaccessible containers, missing states, invalid hierarchy, or tools-reported critical failures are accepted silently.
- [ ] Expected: tool observations and defects are recorded with reproducing state so fixes can be verified in the same configurations.

## 11. Known M2 limitations

The following limitations are intentional for M2 and are **not implemented**:

- [ ] **Audio creation remains disabled.** M2 cannot select audio files, read audio durations or metadata with TagLib#, use optional ffprobe, create a new CUE draft from audio, or validate INDEX times against audio duration. Add Track only edits the currently loaded CUE under an available FILE target.
- [ ] **Document import remains disabled.** M2 cannot import TXT, LRC, CSV, or TSV song information, show an import preview, perform matching/field selection, or apply patch/replace operations.

Record these limitations verbatim in release communications and do not present their absence as an accessibility result.
