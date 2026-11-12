# Accessible CUE Editor Milestone 2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add the .NET Framework 4.8 WinForms screen-reader-first editing shell for opening, inspecting, editing, validating, and saving existing CUE files.

**Architecture:** Extend the UI-independent `CueEditor.Core` with a tested workspace/editing layer, then add a thin WinForms project that binds commands and controls to that layer. The form uses traditional WinForms menus, native controls, explicit edit actions, short accessible names, predictable focus, and accessible status/error reporting.

**Tech Stack:** C#, .NET Framework 4.8, WinForms, xUnit, existing `CueEditor.Core`.

## Global Constraints

- Target framework is exactly `<TargetFramework>net48</TargetFramework>`.
- `CueEditor.Core` must never reference WinForms.
- The WinForms executable may reference Core; Core must never reference the UI.
- Use .NET Framework 4.8 WinForms `MainMenu` and `ContextMenu`; do not default to `MenuStrip` or `ContextMenuStrip`.
- Use native `ListView`, `TextBox`, `Label`, `Button`, `ComboBox`, and `NumericUpDown`.
- Every focusable control needs a short semantic `AccessibleName`; accessible names must not include control-type words.
- Tab order must follow task flow.
- Selecting a track must not open an editor or execute expensive work.
- Editing requires explicit Enter, menu command, context command, or button.
- Destructive actions require confirmation; unsaved changes require save/discard/cancel confirmation.
- Existing CUE unknown content and exact line endings must be preserved unless the user edits that content.
- Save uses `CueStorage`; opened files preserve source encoding; new document default is UTF-8 BOM.
- Direct D-drive `dotnet test` may falsely discover zero tests. The authoritative command is:
  `powershell -ExecutionPolicy Bypass -File .superpowers/sdd/run-tests-on-clean-c.ps1`
- Before implementation, create a worktree with `git worktree add .worktrees/accessible-cue-editor-m2 -b feature/accessible-cue-editor-m2`.
- Work only inside `projects/accessible-cue-editor` plus the new plan document; do not implement audio metadata, ffprobe, document import, or waveform features in Milestone 2.
- Root `.gitignore` ignores `/projects/`; stage project files with `git add -f`. Do not modify root `.gitignore`.
- Milestone baseline is 57 passing tests.

---

## File Structure

```text
projects/accessible-cue-editor/
  AccessibleCueEditor.sln
  src/CueEditor.Core/
    CueDocumentEditor.cs
    CueIndexContractTests support in CueParserTests.cs
    CueTrackModels.cs
    CueWorkspace.cs
  src/CueEditor/
    CueEditor.csproj
    Program.cs
    MainForm.cs
    MainForm.Layout.cs
    MainForm.Workspace.cs
    MainForm.TrackActions.cs
    MainForm.Status.cs
    EncodingDialog.cs
    TrackEditorForm.cs
  tests/CueEditor.Core.Tests/
    CueDocumentEditorTests.cs
    CueWorkspaceTests.cs
    CueParserTests.cs
  docs/
    accessibility/milestone-2-checklist.md
```

Responsibilities:

- `CueDocumentEditor` performs tested, UI-free structural edits.
- `CueWorkspace` owns current path, encoding, dirty state, diagnostics, and save/load behavior.
- `MainForm` owns command handling and screen-reader interaction only.
- `TrackEditorForm` collects one track edit and does not mutate the document directly.
- `EncodingDialog` collects an explicit encoding choice for Save As.
- No form invokes parser internals directly.

---

### Task 1: Normalize INDEX argument contract

**Files:**
- Modify: `projects/accessible-cue-editor/src/CueEditor.Core/CueModel.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor.Core/CueParser.cs`
- Modify: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueParserTests.cs`

**Interfaces:**
- Produces: `CueIndexNode.IndexNumber` and `CueIndexNode.Time` read operands at indexes 0 and 1, consistent with FILE/TRACK.

- [ ] **Step 1: Add a failing regression test**

Add to `CueParserTests`:

```csharp
    [Fact]
    public void ParseText_treats_index_arguments_as_operands()
    {
        const string text = "FILE \"a.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 02:03:04\r\n";

        var result = CueParser.ParseText(text);
        var index = result.Document.Files.Single().Tracks.Single().Entries.OfType<CueIndexNode>().Single();

        Assert.True(result.Document.Issues.All(issue => issue.Severity != CueIssueSeverity.Error));
        Assert.Equal(1, index.IndexNumber);
        Assert.Equal(new CueTime(2, 3, 4), index.Time);
        Assert.Equal(new[] { "01", "02:03:04" }, index.Command.Arguments);
    }
```

- [ ] **Step 2: Run tests and verify RED**

Run: `dotnet test --configuration Debug --nologo`  
Expected: compilation/behavior fails because INDEX still includes or expects the command token.

- [ ] **Step 3: Fix parser and index model**

In `CueParser.ParseNode`, construct INDEX with `commandArguments`, not command plus arguments, and validate exactly two operands. In `CueIndexNode`, read operand 0 as index number and operand 1 as time.

- [ ] **Step 4: Run all tests and verify GREEN**

Run the authoritative clean-C test script. Expected: baseline remains 57 passing or increases by one newly executed test; no failures.

- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueModel.cs' 'projects/accessible-cue-editor/src/CueEditor.Core/CueParser.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueParserTests.cs'
git commit -m "refactor: normalize cue index arguments"
```

---

### Task 2: Add UI-free track view/edit models

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/CueTrackModels.cs`

**Interfaces:**
- Produces:

```csharp
public sealed record CueTrackRow(
    int TrackNumber,
    string Title,
    string Performer,
    string StartTime,
    string AudioFilePath,
    string Status);

public sealed class CueTrackEdit
{
    public int TrackNumber { get; set; } = 1;
    public string TrackType { get; set; } = "AUDIO";
    public string Title { get; set; } = string.Empty;
    public string Performer { get; set; } = string.Empty;
    public string Songwriter { get; set; } = string.Empty;
    public string Index00 { get; set; } = string.Empty;
    public string Index01 { get; set; } = "00:00:00";
}
```

- [ ] **Step 1: Create model file with the exact records above.**
- [ ] **Step 2: Build** and verify zero errors.
- [ ] **Step 3: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueTrackModels.cs'
git commit -m "feat: add cue track editor models"
```

---

### Task 3: Add tested CUE document editing operations

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/CueDocumentEditor.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueDocumentEditorTests.cs`

**Interfaces:**

```csharp
public static class CueDocumentEditor
{
    public static IReadOnlyList<CueFileNode> GetFiles(CueDocument document);
    public static IReadOnlyList<CueTrackNode> GetTracks(CueDocument document);
    public static CueTrackEdit GetTrackEdit(CueDocument document, int trackIndex);
    public static CueTrackRow GetTrackRow(CueDocument document, int trackIndex);
    public static void UpdateTrack(CueDocument document, int trackIndex, CueTrackEdit edit);
    public static void AddTrack(CueDocument document, CueTrackEdit edit, string? targetAudioFilePath = null);
    public static void DeleteTrack(CueDocument document, int trackIndex);
    public static void MoveTrack(CueDocument document, int trackIndex, int offset);
    public static string? GetAlbumText(CueDocument document, string command);
    public static void SetAlbumText(CueDocument document, string command, string? value);
}
```

Required behavior:

- Track indexes are global across all FILE sections.
- `UpdateTrack` updates TRACK number/type, TITLE, PERFORMER, SONGWRITER, INDEX 00, and INDEX 01.
- Missing text commands and indexes are created; existing commands are updated without changing their list position.
- `AddTrack` targets the selected FILE when the path matches; otherwise targets the first FILE. If there is no FILE, it creates a valid non-synthetic FILE using `targetAudioFilePath`.
- `DeleteTrack` removes only the selected track node and its entries.
- `MoveTrack(-1)` moves one position earlier within its FILE; `MoveTrack(+1)` moves one position later.
- `GetAlbumText` reads a preamble command before the first FILE; if absent it may read header commands before the first TRACK. `SetAlbumText` updates the existing command in place or creates it in the preamble.
- Unknown commands and unrelated entries remain in place.

- [ ] **Step 1: Write failing tests for global reads, update, add, delete, move, and album fields.**
- [ ] **Step 2: Run and verify RED.**
- [ ] **Step 3: Implement operations using only public model APIs.**
- [ ] **Step 4: Run clean-C tests and verify all pass.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueDocumentEditor.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueDocumentEditorTests.cs'
git commit -m "feat: add cue document editing operations"
```

---

### Task 4: Add CueWorkspace state and save/load workflow

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/CueWorkspace.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueWorkspaceTests.cs`

**Interfaces:**

```csharp
public sealed class CueWorkspace
{
    public CueDocument Document { get; }
    public string FilePath { get; }
    public CueEncodingInfo Encoding { get; }
    public bool CreateBackup { get; set; } = true;
    public bool IsDirty { get; }
    public IReadOnlyList<CueIssue> Issues { get; }
    public IReadOnlyList<CueTrackRow> TrackRows { get; }
    public string AlbumTitle { get; }
    public string AlbumPerformer { get; }

    public static CueWorkspace Load(string path);
    public static CueWorkspace NewDocument();
    public void Refresh();
    public void Save();
    public void SaveAs(string path, CueEncodingInfo encoding, bool createBackup);
    public void SetAlbumInfo(string title, string performer);
    public void UpdateTrack(int trackIndex, CueTrackEdit edit);
    public void AddTrack(CueTrackEdit edit, string? targetAudioFilePath = null);
    public void DeleteTrack(int trackIndex);
    public void MoveTrack(int trackIndex, int offset);
}
```

Required behavior:

- `Load` wraps `CueStorage.Load`, preserves the returned encoding/path, and immediately validates.
- `NewDocument` creates an empty document with CRLF/final newline and uses `CueStorage.NewDocumentEncoding` on save.
- Every mutation marks dirty and refreshes diagnostics.
- `Save` writes to the current path with the current encoding and backup setting, then clears dirty state.
- `SaveAs` writes to the requested path/encoding, then adopts that path/encoding and clears dirty state.
- Diagnostics replace parser issues with `CueValidator.Validate` output plus any parser errors/warnings that are still relevant.

- [ ] **Step 1: Write failing tests for load, dirty state, save encoding, save-as, track CRUD, and diagnostics refresh.**
- [ ] **Step 2: Run and verify RED.**
- [ ] **Step 3: Implement `CueWorkspace`.**
- [ ] **Step 4: Run clean-C tests and verify all pass.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor.Core/CueWorkspace.cs' 'projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueWorkspaceTests.cs'
git commit -m "feat: add cue workspace state"
```

---

### Task 5: Create the WinForms executable shell

**Files:**
- Modify: `projects/accessible-cue-editor/AccessibleCueEditor.sln`
- Create: `projects/accessible-cue-editor/src/CueEditor/CueEditor.csproj`
- Create: `projects/accessible-cue-editor/src/CueEditor/Program.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor/MainForm.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor/MainForm.Layout.cs`

**Project settings:**

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms>
    <EnableWindowsTargeting>true</EnableWindowsTargeting>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <RootNamespace>CueEditor</RootNamespace>
    <AssemblyName>CueEditor</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CueEditor.Core\CueEditor.Core.csproj" />
  </ItemGroup>
</Project>
```

Required shell:

- Add the UI project to the solution.
- `Program.Main` uses `[STAThread]`, enables visual styles, sets default text rendering, and runs `MainForm`.
- `MainForm.Text` is `Accessible CUE Editor`.
- Traditional main menu contains File, Track, Diagnostics, Help.
- File commands: Open, Save, Save As, Exit. Import commands are not present in M2.
- Track commands: Edit Selected, Add Track, Delete Selected, Move Up, Move Down.
- Help contains Keyboard Help.
- `Ctrl+O`, `Ctrl+S`, `Ctrl+Shift+S`, `Delete`, `Insert`, `Alt+Up`, `Alt+Down`, and `F1` are wired where applicable.
- `Insert` and Delete require explicit confirmation only for Delete.
- The form suppresses default validation and handles exceptions with standard modal dialogs.

- [ ] **Step 1: Add project and shell files.**
- [ ] **Step 2: Add to solution.**
- [ ] **Step 3: Build solution.**
- [ ] **Step 4: Run clean-C test script; all Core tests still pass.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/AccessibleCueEditor.sln' 'projects/accessible-cue-editor/src/CueEditor'
git commit -m "feat: add accessible winforms shell"
```

---

### Task 6: Build accessible main layout

**Files:**
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Layout.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.cs`

Create a tab-free single-window layout in this order:

1. Current CUE read-only text.
2. Current encoding read-only text.
3. Album title editable text.
4. Album performer editable text.
5. Apply album info button.
6. Track list.
7. Edit, Add, Delete, Move Up, Move Down buttons.
8. Diagnostics list.
9. Operation status read-only text.

Accessibility and behavior requirements:

- Every input/action control gets `AccessibleName` without control-type words.
- Use preceding labels where useful; keep pure layout containers out of the tab chain.
- Album changes apply only through Apply album info.
- ListView uses Details, FullRowSelect, MultiSelect false, HideSelection false.
- ListView columns: Track, Title, Performer, Start, Audio, Status.
- Selection changes only update internal selection state; they must not open dialogs or mutate the document.
- Empty-state text must be concise and understandable.
- Font remains user-scaleable system default; no fixed pixel-dependent custom layout that blocks large-text use.
- Status is a read-only, focusable text control named Operation status.

- [ ] **Step 1: Implement layout and accessible names.**
- [ ] **Step 2: Build.**
- [ ] **Step 3: Launch briefly and tab through the empty form manually or via automated UI smoke.**
- [ ] **Step 4: Run authoritative tests.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor/MainForm.cs' 'projects/accessible-cue-editor/src/CueEditor/MainForm.Layout.cs'
git commit -m "feat: add accessible cue main layout"
```

---

### Task 7: Bind open, save, encoding, and unsaved-change flow

**Files:**
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Workspace.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Status.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor/EncodingDialog.cs`

Required behavior:

- Open shows a CUE file picker and calls `CueWorkspace.Load`.
- Save uses current path/encoding; if none exists, opens Save As.
- Save As shows `SaveFileDialog`, then `EncodingDialog`.
- EncodingDialog offers UTF-8 BOM, UTF-8, GB18030, Windows ANSI; the initial selection is the workspace encoding.
- Save defaults backup creation to enabled; expose a Backup check box near the save commands.
- Save success updates path, encoding, dirty state, diagnostics, status, and list.
- Catch parse, encoding, IO, unauthorized-access, and unexpected exceptions separately enough to display actionable text.
- Parsing/encoding failures must not replace the current workspace.
- Closing or opening over unsaved changes shows Yes/No/Cancel.
- Status messages include completed action and resulting file name; errors include next action.
- Focus remains predictable after dialogs close.

- [ ] **Step 1: Implement dialogs and workspace commands.**
- [ ] **Step 2: Test with a temporary CUE containing unknown commands and mixed line endings.**
- [ ] **Step 3: Verify an unchanged load/save round trip preserves unknown lines and line endings.**
- [ ] **Step 4: Run authoritative tests.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor'
git commit -m "feat: bind cue workspace commands"
```

---

### Task 8: Bind track list and TrackEditorForm

**Files:**
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.TrackActions.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor/TrackEditorForm.cs`

`TrackEditorForm` fields:

- Track number: `NumericUpDown`, minimum 1, maximum 99.
- Track type: ComboBox containing AUDIO, MODE1/2352, MODE2/2352.
- Title, performer, songwriter: single-line TextBox controls.
- INDEX 00 and INDEX 01: TextBox controls accepting `mm:ss:ff`.
- OK and Cancel buttons; Enter confirms only through OK; Escape cancels.
- Invalid track number/time shows a focused error message and does not close the dialog.

Main form behavior:

- Double-click may open the selected track, but Enter/Edit/Track menu are sufficient.
- Add appends to the selected/first audio file.
- Edit loads `CueTrackEdit`, shows dialog, applies through workspace only after OK.
- Delete shows a numbered confirmation and can be canceled.
- Move Up/Move Down are enabled only when movement is valid.
- After every completed action, refresh rows/diagnostics/status and restore a predictable list or action-control focus.

- [ ] **Step 1: Implement dialog and commands.**
- [ ] **Step 2: Manually exercise edit/add/delete/move.**
- [ ] **Step 3: Verify unknown commands are retained after edits.**
- [ ] **Step 4: Run authoritative tests.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor'
git commit -m "feat: bind cue track editing"
```

---

### Task 9: Bind diagnostics, status, help, and focus management

**Files:**
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Status.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.cs`

Required behavior:

- Diagnostics list columns: Severity, Code, Line, Message.
- Diagnostic selection performs no document mutation.
- Track Status column shows short validation summaries; full messages remain in diagnostics.
- Empty diagnostics shows an explicit accessible row or concise status text.
- Keyboard Help opens a dialog listing every shortcut and equivalent menu command.
- Error dialogs use concise title, message, and next step.
- Successful save/open/edit operations update Operation status.
- After dialog dismissal, focus returns to the invoking control or predictable list location.
- Menus preserve Alt/F10, mnemonics, arrow-key navigation, and standard shortcuts.
- Commands are disabled when invalid for current selection/state.

- [ ] **Step 1: Implement diagnostics/help/focus rules.**
- [ ] **Step 2: Exercise the entire workflow without mouse.**
- [ ] **Step 3: Exercise Alt menu navigation.**
- [ ] **Step 4: Run authoritative tests.**
- [ ] **Step 5: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/src/CueEditor'
git commit -m "feat: polish cue ui diagnostics and focus"
```

---

### Task 10: Add accessibility verification and release documentation

**Files:**
- Create: `projects/accessible-cue-editor/docs/accessibility/milestone-2-checklist.md`
- Modify: `projects/accessible-cue-editor/README.md`

The checklist must cover:

- Keyboard-only open/edit/save workflow.
- Keyboard-only add/delete/move workflow.
- Tab order and focus restoration.
- Short accessible names and list-row reading.
- Error/status announcements.
- Narrator and NVDA manual checks.
- Alt/F10 menu navigation.
- High contrast and large text.
- UIA Inspect / Accessibility Insights checks.
- Known limitation: audio creation and document import remain disabled until later milestones.

README updates:

- How to build and launch the WinForms executable.
- Supported M2 commands.
- Keyboard shortcuts.
- Encoding choices.
- Backup behavior.
- Screen-reader verification instructions.
- Explicit M3/M4 feature status.

- [ ] **Step 1: Add checklist and update README.**
- [ ] **Step 2: Run clean build and authoritative tests.**
- [ ] **Step 3: Commit**

```powershell
git add -f -- 'projects/accessible-cue-editor/docs/accessibility/milestone-2-checklist.md' 'projects/accessible-cue-editor/README.md'
git commit -m "docs: add winforms accessibility verification"
```

---

### Task 11: Final M2 verification and review

**Files:**
- Review only.

- [ ] **Step 1: Run `dotnet build --configuration Debug --nologo`.**
- [ ] **Step 2: Run `.superpowers/sdd/run-tests-on-clean-c.ps1`.**
- [ ] **Step 3: Inspect `git diff --check main...HEAD`.**
- [ ] **Step 4: Verify no Core reference to WinForms and no accidental audio/import implementation.**
- [ ] **Step 5: Perform a whole-branch review covering spec compliance, accessibility, state mutation, exception handling, and focus behavior.**
- [ ] **Step 6: Fix Critical/Important findings and re-review before completion.**

---

## Self-Review

### Scope

This plan implements Milestone 2 only: the accessible WinForms editing shell. It does not implement audio duration support, ffprobe, TXT/LRC/CSV/TSV import, or audio splitting.

### No placeholders

All tasks identify exact files, behavior, test requirements, and commands. Core operations are specified by exact signatures. UI tasks specify exact controls, commands, keyboard behavior, focus rules, and acceptance checks rather than leaving UX undefined.

### Dependency consistency

Tasks 1–4 create tested Core operations before UI binding. Task 5 creates the executable shell. Tasks 6–9 incrementally bind controls and commands. Task 10–11 verify accessibility and whole-branch quality.
