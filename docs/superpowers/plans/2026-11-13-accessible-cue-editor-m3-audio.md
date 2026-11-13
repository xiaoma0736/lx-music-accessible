# Accessible CUE Editor Milestone 3 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the user select one complete audio file, read its duration and basic metadata with TagLib# or optional ffprobe, create an editable Simplified-Chinese WinForms CUE draft, and validate INDEX times against the audio duration.

**Architecture:** Keep all audio reading, draft creation, optional ffprobe support, settings persistence, and duration validation in `CueEditor.Core`. Add a thin WinForms workflow for selecting audio, showing audio information, editing the generated draft, and configuring the optional ffprobe path. UI must continue to use traditional menus and native accessible controls.

**Tech Stack:** C#, .NET Framework 4.8, WinForms, TagLibSharp 2.3.0, optional ffprobe, xUnit.

## Global Constraints

- Target framework is exactly `<TargetFramework>net48</TargetFramework>`.
- `CueEditor.Core` must never reference WinForms.
- `TagLibSharp` version is exactly `2.3.0`.
- TagLib# supports one complete audio image; this milestone does not split or transcode audio.
- ffprobe is optional. Missing ffprobe must not prevent TagLib#-supported workflows.
- ffprobe output must not be decoded with replacement characters; malformed or inaccessible files must produce actionable errors.
- Audio duration is runtime metadata. Do not write duration into the `.cue` file.
- Existing CUE unknown commands, line endings, and encoding behavior must remain unchanged.
- The UI language is Simplified Chinese. Technical names such as `AUDIO`, `INDEX 01`, `WAVE`, `FLAC`, `MP3`, `ffprobe`, `TagLib#`, and `UTF-8 BOM` remain unchanged.
- Traditional `MainMenu` and native controls continue to be used. Do not add `MenuStrip`, `ContextMenuStrip`, drag-and-drop-only workflows, or destructive focus behavior.
- Every focusable/actionable control has a short semantic Simplified-Chinese `AccessibleName` without control-type words.
- Opening/importing over unsaved changes uses the existing Yes/No/Cancel confirmation with Cancel safe default.
- `CueEditor.Core` tests are authoritative via `.superpowers/sdd/run-tests-on-clean-c.ps1`. Current baseline is 110 passing tests.
- Before implementation, create worktree `.worktrees/accessible-cue-editor-m3` and branch `feature/accessible-cue-editor-m3`.
- Root `.gitignore` ignores `/projects/`; stage project files with `git add -f -u` or explicit `git add -f <file>`. Do not modify root `.gitignore`.

---

## File Structure

```text
projects/accessible-cue-editor/
  src/CueEditor.Core/
    Audio/
      AudioInfo.cs
      AudioMetadataService.cs
      AudioSettings.cs
      AudioSettingsStore.cs
      CueAudioDocumentFactory.cs
      CueAudioValidator.cs
      FFProbeAudioMetadataReader.cs
      FFProbeProcessRunner.cs
      TagLibAudioMetadataReader.cs
    CueWorkspace.cs
    CueEditor.Core.csproj
  src/CueEditor/
    AudioSettingsDialog.cs
    MainForm.cs
    MainForm.Layout.cs
    MainForm.Status.cs
    MainForm.Workspace.cs
  tests/CueEditor.Core.Tests/
    Audio/*.cs
  docs/
    accessibility/milestone-3-checklist.md
  README.md
```

Responsibilities:

- `TagLibAudioMetadataReader` reads supported files through TagLib#.
- `FFProbeAudioMetadataReader` is optional fallback and parses ffprobe JSON output.
- `AudioMetadataService` owns the ordered fallback strategy.
- `CueAudioDocumentFactory` creates a one-track CUE draft from audio metadata.
- `CueAudioValidator` compares CUE INDEX times with audio duration.
- `AudioSettingsStore` persists only the optional ffprobe path.
- WinForms files select audio, show metadata/status, edit the draft, and configure ffprobe.

---

### Task 1: Add TagLib# and audio metadata model

**Files:**
- Modify: `projects/accessible-cue-editor/src/CueEditor.Core/CueEditor.Core.csproj`
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/AudioInfo.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/TagLibAudioMetadataReader.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/Audio/TagLibAudioMetadataReaderTests.cs`

**Interfaces:**

```csharp
public sealed record AudioInfo(
    string FilePath,
    TimeSpan Duration,
    string Title,
    string Album,
    string Performer,
    string CueFileType,
    string Source);

public sealed class TagLibAudioMetadataReader
{
    public AudioInfo Read(string audioFilePath);
}
```

**Requirements:**

- Add `<PackageReference Include="TagLibSharp" Version="2.3.0" />` to Core.
- `Read` receives a non-empty path and returns a full path.
- Read duration from `TagLib.File.Create(path).Properties.Duration`.
- Read title, album, performer or album artist; empty metadata becomes `string.Empty`.
- Preserve the chosen audio path as `FilePath`.
- Determine `CueFileType` from extension: `.wav` => `WAVE`, `.flac` => `FLAC`, `.mp3` => `MP3`, `.aiff`/`.aif` => `AIFF`; otherwise uppercase extension without dot.
- Set `Source` to `"TagLib#"`.
- Wrap TagLib# failures in a new `AudioMetadataException` containing the file path and a Simplified-Chinese actionable message; preserve the original exception as `InnerException`.
- Do not open or write audio content in production except through TagLib#.

**TDD:**

- Generate a valid short PCM WAV in the test using `BinaryWriter`; verify duration is greater than zero, source is `TagLib#`, path is full, and title/performer fields do not throw.
- Add a corrupt-file test expecting `AudioMetadataException`.

**Acceptance:**

- `dotnet build ... --nologo` passes.
- Authoritative clean-C test suite passes; new tests execute successfully.

**Commit:** `feat: add audio metadata model and taglib reader`

---

### Task 2: Add ffprobe fallback reader

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/FFProbeProcessRunner.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/FFProbeAudioMetadataReader.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/Audio/FFProbeAudioMetadataReaderTests.cs`

**Interfaces:**

```csharp
public interface IFFProbeProcessRunner
{
    string Run(string ffprobePath, string arguments);
}

public sealed class FFProbeProcessRunner : IFFProbeProcessRunner
{
    public string Run(string ffprobePath, string arguments);
}

public sealed class FFProbeAudioMetadataReader
{
    public FFProbeAudioMetadataReader(
        string ffprobePath,
        IFFProbeProcessRunner runner);
    public AudioInfo Read(string audioFilePath);
}
```

**Requirements:**

- Production command arguments are:
  `-v error -print_format json -show_format -i "<audio path>"`
- The runner starts the configured executable, waits with a 10-second timeout, kills a timed-out process, and captures stdout/stderr.
- Nonzero exit, timeout, missing executable, or empty output throws `AudioMetadataException` with Simplified-Chinese next-step text.
- Parse `format.duration` as invariant decimal and convert with `TimeSpan.FromSeconds`.
- Parse `format.tags.title`, `format.tags.artist`, and `format.tags.album` when present. Missing values become empty strings.
- `CueFileType` uses the same extension rules as Task 1. Extract this shared rule into one Core helper; do not duplicate it.
- `Source` is `"ffprobe"`.
- Tests inject `IFFProbeProcessRunner`; do not require a real ffprobe binary.
- Test valid JSON, missing duration, malformed duration, nonzero exit, and timeout.

**Acceptance:**

- Build passes.
- New tests pass and prior tests remain green.

**Commit:** `feat: add optional ffprobe audio reader`

---

### Task 3: Add ordered metadata service

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/AudioMetadataService.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/Audio/AudioMetadataServiceTests.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor.Core/CueEditor.Core.csproj`, if a shared extension helper needs its own file

**Interfaces:**

```csharp
public sealed class AudioMetadataService
{
    public AudioMetadataService(
        TagLibAudioMetadataReader tagLibReader,
        FFProbeAudioMetadataReader? ffprobeReader);
    public AudioInfo Read(string audioFilePath);
}
```

**Requirements:**

- Always try TagLib# first.
- If TagLib# succeeds, return its result and do not run ffprobe.
- If TagLib# fails and no ffprobe reader/path is configured, throw `AudioMetadataException` explaining that TagLib# cannot read the file and optional ffprobe can be configured in 文件 > 音频设置.
- If TagLib# fails and ffprobe is configured, return ffprobe result.
- If both fail, throw an `AudioMetadataException` that includes both high-level reasons and the next action; do not expose raw stack text as the user message.
- Treat null/empty/whitespace ffprobe path as unconfigured.
- Tests use a corrupt/unknown extension file and a fake ffprobe runner.

**Acceptance:**

- TagLib#-only success, ffprobe fallback, no-fallback failure, and both-fail behavior are covered.
- Prior suite remains green.

**Commit:** `feat: add audio metadata fallback service`

---

### Task 4: Persist optional ffprobe path

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/AudioSettings.cs`
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/AudioSettingsStore.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/Audio/AudioSettingsStoreTests.cs`

**Interfaces:**

```csharp
public sealed class AudioSettings
{
    public string FFprobePath { get; set; } = string.Empty;
}

public sealed class AudioSettingsStore
{
    public AudioSettingsStore(string settingsFilePath);
    public AudioSettings Load();
    public void Save(AudioSettings settings);
    public static string GetDefaultPath();
}
```

**Requirements:**

- Use XML serialization.
- Default path is `%APPDATA%\AccessibleCueEditor\audio-settings.xml`.
- `Load` returns an empty settings object when the file does not exist.
- `Save` creates the directory, writes through a temporary file, and replaces the destination.
- Trim the ffprobe path; null becomes empty.
- Invalid XML throws a Simplified-Chinese `InvalidDataException`; it must not silently reset user settings.
- Tests cover default load, save/load round trip, trimming, directory creation, and invalid XML.

**Acceptance:**

- All new tests pass; no prior test regresses.

**Commit:** `feat: persist optional audio settings`

---

### Task 5: Create CUE draft from audio metadata

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/CueAudioDocumentFactory.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor.Core/CueWorkspace.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/Audio/CueAudioDocumentFactoryTests.cs`
- Modify: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/CueWorkspaceTests.cs`

**Interfaces:**

```csharp
public static class CueAudioDocumentFactory
{
    public static CueDocument Create(AudioInfo audio);
}

public sealed class CueWorkspace
{
    public AudioInfo? AudioInfo { get; }
    public static CueWorkspace FromAudio(AudioInfo audio);
}
```

**Requirements:**

- Generated draft uses UTF-8 BOM defaults through `CueStorage.NewDocumentEncoding`, CRLF, and a final newline.
- Generated draft has one `FILE` section using `audio.FilePath` and `audio.CueFileType`.
- Generated draft has `TRACK 01 AUDIO`, `INDEX 01 00:00:00`.
- If audio title is non-empty, set track TITLE; if audio performer is non-empty, set track PERFORMER.
- If album title/performer metadata is non-empty, set document-level album fields without conflicting with later FILE headers.
- `CueWorkspace.FromAudio` stores `AudioInfo`, uses the generated document, marks the draft dirty, and refreshes validation.
- Existing save/load/edit operations continue unchanged.
- Tests verify FILE, TRACK, INDEX, metadata placement, dirty state, and a valid empty metadata draft.

**Acceptance:**

- Clean-C suite passes.
- Unknown CUE preservation tests remain green.

**Commit:** `feat: create cue drafts from audio metadata`

---

### Task 6: Validate INDEX times against audio duration

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor.Core/Audio/CueAudioValidator.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor.Core/CueWorkspace.cs`
- Create: `projects/accessible-cue-editor/tests/CueEditor.Core.Tests/Audio/CueAudioValidatorTests.cs`

**Interfaces:**

```csharp
public static class CueAudioValidator
{
    public static IEnumerable<CueIssue> Validate(
        CueDocument document,
        AudioInfo audio);
}
```

**Requirements:**

- Compare every valid `INDEX` time with audio duration using CDDA frames.
- Any INDEX after the audio duration is an Error.
- A non-positive duration is an Error.
- Invalid or missing INDEX values are already handled by existing parser/validator; do not duplicate those diagnostics.
- Use issue codes `AUDIO001` for duration errors and `AUDIO002` for INDEX-over-duration errors.
- Messages use Simplified Chinese and include track number, INDEX number, offending time, and audio duration.
- `CueWorkspace.Refresh` appends these issues when `AudioInfo` is present.
- Tests cover within-duration boundary equality, over-duration INDEX 00/01, multiple tracks, non-positive duration, and global track ordering unaffected.

**Acceptance:**

- All audio-duration tests pass; M1/M2 structural tests remain green.

**Commit:** `feat: validate cue indexes against audio duration`

---

### Task 7: Add optional ffprobe settings dialog

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor/AudioSettingsDialog.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Layout.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Workspace.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Status.cs`

**Interfaces and behavior:**

- File menu gains `音频设置(&P)...` below file commands or in a logical audio group.
- Dialog fields:
  - Label and editable text: `ffprobe 路径（可选）`
  - `浏览...` button with `OpenFileDialog`
  - `清除` button
  - Read-only help text explaining that ffprobe is only a fallback
  - 确定 / 取消
- Dialog preselects the saved ffprobe path.
- OK trims and saves the path through `AudioSettingsStore`; Cancel changes nothing.
- Browser filter uses `ffprobe 可执行文件|ffprobe.exe|所有文件 (*.*)|*.*`.
- Save success updates operation status; failures use actionable Simplified-Chinese dialogs.
- Every focusable control has a short semantic accessible name; TabIndex follows label/path/browse/clear/help/OK/Cancel.
- File menu remains traditional `MainMenu`.

**Acceptance:**

- Build passes.
- Manual keyboard smoke check: Tab through dialog, browse, clear, OK, Cancel.
- Authoritative tests remain green.

**Commit:** `feat: add optional ffprobe settings dialog`

---

### Task 8: Add import-audio command and audio draft UI

**Files:**
- Create: `projects/accessible-cue-editor/src/CueEditor/AudioSettingsDialog.cs`, if not already created
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Layout.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Workspace.cs`
- Modify: `projects/accessible-cue-editor/src/CueEditor/MainForm.Status.cs`

**UI behavior:**

- File menu gains `从音频新建(&N)` with `Ctrl+N`.
- `Ctrl+N` checks unsaved changes first.
- Audio open dialog filter:
  `常见音频文件|*.wav;*.flac;*.mp3;*.m4a;*.aac;*.ogg;*.oga;*.ape;*.wv|所有文件 (*.*)|*.*`
- `CheckFileExists` is enabled.
- Load metadata using `AudioMetadataService` and configured ffprobe settings.
- On success, replace current workspace only after metadata and draft creation succeed.
- Display new read-only fields:
  - 音频文件
  - 音频时长
- Show `未读取音频。` when no audio is loaded; show duration in `hh:mm:ss` when loaded.
- Status includes audio file name and duration; the draft is editable and saveable through existing Save/Save As.
- TagLib# or ffprobe failures never replace the current workspace.
- Focus returns predictably to the invoking control or a usable main control.
- No audio splitting, playback, waveform rendering, or drag-and-drop is added.

**Acceptance:**

- Build passes.
- Manual keyboard smoke test can create a draft from a WAV, see audio path/duration, edit track title, and Save As.
- Authoritative tests remain green.

**Commit:** `feat: add audio import cue draft workflow`

---

### Task 9: Update Simplified-Chinese docs and accessibility checklist

**Files:**
- Modify: `projects/accessible-cue-editor/README.md`
- Create: `projects/accessible-cue-editor/docs/accessibility/milestone-3-checklist.md`

**Documentation requirements:**

- Update milestone status: M3 implemented, M4/M5 remain not implemented.
- Document audio import workflow, supported draft behavior, TagLib#, optional ffprobe, duration validation, settings storage, and known limits.
- Explain that no audio splitting/transcoding/playback/waveform is performed.
- Explain metadata is read only for drafting; audio content is not modified.
- Update File menu, shortcuts, status/error behavior, and encoding sections.
- M3 accessibility checklist must cover:
  - keyboard-only audio import,
  - ffprobe settings dialog,
  - audio path/duration announcement,
  - INDEX-over-duration diagnostics,
  - Narrator and NVDA manual checks,
  - Alt/F10 menu behavior,
  - high contrast/large text,
  - UIA Inspect / Accessibility Insights.
- Do not claim screen-reader compliance until manual checks pass.

**Acceptance:**

- Build passes.
- Clean-C test suite passes.
- Docs accurately match implemented UI.

**Commit:** `docs: add audio workflow and accessibility checks`

---

### Task 10: Final M3 verification and whole-branch review

**Files:** review only.

**Verification:**

- Run `dotnet build projects/accessible-cue-editor/AccessibleCueEditor.sln --configuration Debug --nologo`.
- Run `.superpowers/sdd/run-tests-on-clean-c.ps1`.
- Run `git diff --check main...HEAD`.
- Verify exact `net48`; Core has no WinForms reference.
- Verify `TagLibSharp` is exactly `2.3.0`.
- Verify no audio splitting/transcoding/playback/waveform and no M4 document import.
- Review process timeout handling, exception data, UI focus, accessibility, Simplified-Chinese wording, and preservation behavior.
- Dispatch a fresh whole-branch reviewer.
- Fix Critical/Important findings and re-review before completion.

**Completion condition:** final reviewer approves code and tests; manual Narrator/NVDA/UIA verification remains a release gate tracked by the checklist.

---

## Self-Review

### Scope

This plan implements M3 only: audio metadata import, CUE draft creation, optional ffprobe, and duration-aware validation. It does not implement audio splitting, transcoding, playback, waveform editing, or document import.

### Dependency order

Tasks 1–2 establish metadata readers. Task 3 combines them. Task 4 persists optional ffprobe. Tasks 5–6 turn metadata into an editable, duration-aware CUE workflow. Tasks 7–8 expose it accessibly. Tasks 9–10 document and verify.

### Placeholder scan

No task uses TBD, TODO, “implement later”, or unspecified acceptance. Exact dependencies, interfaces, behaviors, codes, commands, and test requirements are specified.
