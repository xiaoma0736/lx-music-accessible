# CUE One-Click Repair Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Add an experimental, preview-only repair workflow for track-number and TRACK-line formatting issues.

**Architecture:** Add a core-only `CueRepairService` that analyzes without mutation and applies explicit proposal objects. Add a modal WinForms preview dialog, a diagnostics-area action, and refresh the existing workspace without saving to disk.

**Tech Stack:** .NET Framework 4.8, C# latest, Windows Forms, xUnit.

## Global Constraints

- Do not save automatically; the user must manually save with the existing save workflow.
- Do not repair INDEX problems, audio paths, unknown commands, metadata, or batch folders in this phase.
- Number tracks globally by document order across all FILE sections.
- Only display proposals that change the source line.
- Keep accessible labels concise and keyboard-operable; the safe default action is cancel.
- Preserve the experimental designation in user-facing text.

## File Structure

- Create `src/CueEditor.Core/Repairs/CueRepairModels.cs`: proposal/analysis records.
- Create `src/CueEditor.Core/Repairs/CueRepairService.cs`: analyze and apply logic.
- Create `tests/CueEditor.Core.Tests/Repairs/CueRepairServiceTests.cs`: core behavior tests.
- Create `src/CueEditor/CueRepairPreviewDialog.cs`: modal preview and confirmation UI.
- Modify `src/CueEditor/MainForm.Layout.cs`: add action and enable-state wiring.
- Modify `src/CueEditor/MainForm.cs`: open preview, apply confirmed proposals, refresh, and report status.
- Modify `README.md` and `docs/accessibility/milestone-4-checklist.md`: document the experimental feature.

---

### Task 1: Core repair analysis

**Files:**
- Create: `src/CueEditor.Core/Repairs/CueRepairModels.cs`
- Create: `src/CueEditor.Core/Repairs/CueRepairService.cs`
- Test: `tests/CueEditor.Core.Tests/Repairs/CueRepairServiceTests.cs`

**Interfaces:**
- Consumes: `CueDocument`, `CueDocumentEditor.GetTracks`, `CueText.FormatCommand`, `CueTrackNode`.
- Produces:
  - `CueRepairProposal` with `LineNumber`, `Category`, `Reason`, `OriginalText`, `RepairedText`, `TargetNumber`, `TrackIndex`.
  - `CueRepairAnalysis` with `Proposals` and `UnrepairableIssues`.
  - `CueRepairService.Analyze(CueDocument): CueRepairAnalysis`
  - `CueRepairService.Apply(CueDocument, IReadOnlyList<CueRepairProposal>)`

- [x] Write failing tests: no proposals for valid document; analyze does not mutate; discontinuity becomes a single proposal; duplicate sequence renumbers subsequent changed lines only; malformed TRACK gets canonical two-argument text.
- [x] Run core tests and verify expected compile/behavior failures.
- [x] Implement immutable proposal/analysis models.
- [x] Implement global target-number analysis and malformed-line analysis.
- [x] Run repair tests and verify pass.
- [x] Commit core analysis.

### Task 2: Core repair application

**Files:**
- Modify: `src/CueEditor.Core/Repairs/CueRepairService.cs`
- Test: `tests/CueEditor.Core.Tests/Repairs/CueRepairServiceTests.cs`

**Interfaces:**
- Consumes: `CueRepairProposal`, `CueDocumentEditor.GetTracks`, `CueText.FormatCommand`.
- Produces: `Apply(CueDocument, IReadOnlyList<CueRepairProposal>)`, updating `Command.Arguments`, `Command.RawText`, and track `RawText`.

- [x] Write failing tests: Apply changes only proposed track lines; empty list is a no-op; stale proposal line/track rejected; CueWriter output contains repaired lines.
- [x] Run tests and verify expected failures.
- [x] Implement defensive lookup and canonical command update.
- [x] Run repair tests and verify pass.
- [x] Commit core application.

### Task 3: Repair preview dialog

**Files:**
- Create: `src/CueEditor/CueRepairPreviewDialog.cs`

**Interfaces:**
- Consumes: `CueRepairAnalysis`.
- Produces: `DialogResult.OK` after “应用修复”; exposes `SelectedProposals`; cancel remains the default action.

- [x] Add dialog construction: summary, five-column accessible ListView, cancel-default buttons.
- [x] Build project to verify layout compiles.
- [x] Add UI smoke check by launching and inspecting with keyboard/UIA.
- [x] Commit preview dialog.

### Task 4: Main form integration

**Files:**
- Modify: `src/CueEditor/MainForm.Layout.cs`
- Modify: `src/CueEditor/MainForm.cs`
- Modify: `src/CueEditor/MainForm.Status.cs`

**Interfaces:**
- Consumes: `CueRepairService`, `CueRepairPreviewDialog`, `workspace`.
- Produces: `RepairDocument()` workflow with no-save semantics, refreshed lists, and accessible status.

- [x] Add “一键修复（实验性）” button/menu and enable only with a document.
- [x] Implement analyze, preview, confirmed apply, refresh, and status messaging.
- [x] Build solution and run all tests.
- [x] Commit integration.

### Task 5: Documentation and release verification

**Files:**
- Modify: `README.md`
- Modify: `docs/accessibility/milestone-4-checklist.md`

- [x] Document behavior, preview, non-goals, and manual-save requirement.
- [x] Run full tests and Release build.
- [x] Publish updated binaries to `C:\Tools\CueEditor`.
- [x] Run an end-to-end temporary-file repair and verify no disk write occurred before explicit save.
- [x] Commit documentation.

