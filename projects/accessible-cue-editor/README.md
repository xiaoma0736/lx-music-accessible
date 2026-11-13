# Accessible CUE Editor

This project provides an accessible Windows CUE sheet editor for screen reader users.

## Milestone status

The current branch contains Milestone 1 plus Milestone 2:

- **M1:** UI-independent CUE parsing, editing primitives, validation, encoding detection, and atomic save support.
- **M2:** .NET Framework 4.8 WinForms shell for opening, inspecting, editing, validating, and saving existing CUE documents.
- **M3 - not implemented:** audio creation and audio-duration support are disabled. The app does not select audio files, read durations/metadata with TagLib#, use optional ffprobe, create CUE drafts from audio, or validate INDEX times against audio duration.
- **M4 - not implemented:** song-description/document import is disabled. The app does not import TXT, LRC, CSV, or TSV content, show an import preview, perform matching or field selection, or apply patch/replace operations.
- **M5 - not implemented:** final accessibility verification and green release packaging remain future work.

M2 Add Track edits an already loaded CUE under an available FILE target. It is not audio creation. Do not rely on M3 or M4 capabilities.

## Build and launch

Build from the repository root:

```powershell
dotnet build projects/accessible-cue-editor/AccessibleCueEditor.sln --configuration Debug --nologo
```

Launch the built WinForms executable:

```powershell
projects\accessible-cue-editor\src\CueEditor\bin\Debug\net48\CueEditor.exe
```

For a Release build, use `--configuration Release` in the build command and launch `...\bin\Release\net48\CueEditor.exe`.

The app targets .NET Framework 4.8 on Windows. Run tests from the repository root with the clean-copy command in [Testing](#testing); direct D-drive `dotnet test` can falsely discover zero tests.

## Supported M2 commands

### File menu

- **Open** - open an existing CUE file (`Ctrl+O`).
- **Save** - save the open document to its current path and encoding (`Ctrl+S`). If it has no path, this starts Save As.
- **Save As** - choose a path and encoding (`Ctrl+Shift+S`).
- **Exit** - close the app after confirming handling of unsaved changes.

### Track menu

- **Edit Selected** - edit the selected global track.
- **Add Track** - append a track under the selected FILE target when it matches; otherwise the first FILE target (`Insert`; Tracks list only). This is disabled when no suitable target exists or track 99 is reached.
- **Delete Selected** - delete the selected global track after explicit confirmation (`Delete`; Tracks list only).
- **Move Up / Move Down** - move the selected track within its owning FILE (`Alt+Up` / `Alt+Down`).

### Diagnostics and Help menus

- **Validate Document** - refresh validation and show error and warning counts.
- **Keyboard Help** - list shortcuts (`F1`).

Track editing supports track number 1-99, track type `AUDIO`, `MODE1/2352`, or `MODE2/2352`, TITLE, PERFORMER, SONGWRITER, optional INDEX 00, and required INDEX 01. Album TITLE and PERFORMER can be edited and applied. Unknown CUE commands, unrelated content, and existing line endings are preserved unless the user edits the corresponding content.

## Keyboard shortcuts

| Action | Keys |
|---|---|
| File > Open | `Ctrl+O` |
| File > Save | `Ctrl+S` |
| File > Save As | `Ctrl+Shift+S` |
| Track > Add Track, Tracks list focused | `Insert` |
| Track > Delete Selected, Tracks list focused | `Delete` |
| Track > Move Up | `Alt+Up` |
| Track > Move Down | `Alt+Down` |
| Help > Keyboard Help | `F1` |
| Activate menu bar | `Alt` or `F10` |
| Top-level menus | `Alt+F` File, `Alt+T` Track, `Alt+D` Diagnostics, `Alt+H` Help |
| Menus and commands | Arrow keys; `Enter` activates; `Esc` cancels |
| Main controls | `Tab` / `Shift+Tab` |
| Track Editor OK / Cancel | `Enter` / `Esc` |

Track selection uses arrow keys and does not open an editor or mutate the document. Edit requires an explicit menu, command button, or double-click. A Tracks-list `Delete` always asks for confirmation, with **No** as the safe default. In editable album fields, `Insert` and `Delete` retain normal text-editing behavior. Unsaved-change prompts offer Save, discard, or Cancel with Cancel as the safe default.

## Encoding choices

On open, the app detects strict UTF-8 with or without BOM, UTF-16 LE/BE with BOM, GB18030, and Windows ANSI using the system default code page. Detection does not use replacement characters for invalid text.

The current encoding is displayed on the main form. Saving without Save As keeps the opened encoding. Save As offers exactly:

- UTF-8 BOM
- UTF-8 without BOM
- GB18030
- Windows ANSI

UTF-16 sources cannot be selected for Save As; the dialog falls back to UTF-8 BOM and shows the workspace encoding before the choice. Choose an encoding that supports every CUE character. New-document defaults are UTF-8 with BOM, CRLF line endings, and a final newline.

## Backup behavior

**Create backup on save** is checked by default and applies to both Save and Save As when an output file already exists.

- With backup enabled, the previous target file is retained as `<CUE file name>.bak`; each backup-enabled save of an existing target replaces that backup with the prior target contents.
- With backup disabled, the target is replaced without retaining a new backup; an existing `.bak` is removed when possible.
- Saving writes to a temporary file in the target directory and then replaces/moves the target. A new file does not produce a `.bak`.
- Backups are a one-version convenience, not a complete history or undo system.

## Screen reader and accessibility verification

Automated tests do **not** establish screen-reader accessibility. Complete `docs/accessibility/milestone-2-checklist.md` before any accessibility claim. Do not check an item from source inspection alone.

1. Build and launch the executable.
2. Prepare disposable copies of a valid multi-track CUE and an intentionally invalid CUE.
3. Perform every keyboard workflow in the checklist without a mouse.
4. Repeat the workflows separately with Narrator and current NVDA. Verify names, values, list rows/columns, dialog text, disabled states, focus, status, and errors as you use the app.
5. Press `Alt` and `F10` separately, navigate all traditional menus with mnemonics and arrows, then cancel and verify focus.
6. Run **Inspect** and **Accessibility Insights for Windows** over populated, empty, enabled, disabled, success, and error states.
7. Test high contrast and large text / 200% scaling.
8. Record exact tool versions, Windows configuration, expected-versus-observed results, and reproducers. Leave every checklist item unchecked unless the stated expected result was observed. Report unresolved findings as accessibility defects.

In particular, verify that status changes are exposed by each screen reader without unrelated navigation. The M2 status text is text-based and includes error wording, but automatic announcement still requires manual verification.

## Testing

From the repository root, run the authoritative clean-copy test command:

```powershell
powershell -ExecutionPolicy Bypass -File .superpowers/sdd/run-tests-on-clean-c.ps1
```

The expected M2 result is **108 passed / 108 total**. This validates the tested engine/workspace behavior only; it does not substitute for manual accessibility verification.
