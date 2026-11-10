# Independent Task 6 Review

Reviewed commit: `0521a15e6b69daf66383e843b3ba6fb4086af5a2`
Base commit: `3b4380870e15d254705a623bb59cae9617112280`
Branch: `release/final-audit`
Date: 2026-11-09

## Verdict

**SPEC APPROVED / QUALITY APPROVED.**

No Critical or Important finding remains. The implementation satisfies Task 6, the Phase 2 global constraints, the completed-download design, privacy requirements, and the applicable code-level WinForms accessibility requirements. The Minor and Advisory findings below do not block approval.

## Findings

### Critical

None.

### Important

None.

### Minor

- **M1 — Report wording overstates path exposure as selected-only.** `MainForm.SetTasks` calls `FormatQueuePath` for every task and therefore displays the engine-verified `file_path` for every completed, available queue row, not only the currently selected row. This behavior is consistent with the required `保存路径` queue column and the action itself uses only the first selected task. The report sentence “The queue exposes only the selected engine task’s verified path” is consequently inaccurate as written; it should say that the folder action uses only the selected task’s verified path.

### Advisory

- **A1 — Historical RED evidence is not independently replayable.** Task 6 was committed as one commit containing tests and implementation, so the report’s initial RED failures cannot be reconstructed from repository history alone. The current tests are meaningful and all current-state report claims were independently verified except the wording in M1.
- **A2 — Production Explorer invocation is code-inspected rather than directly launched.** Tests inject the launcher and prove the exact resolved file argument; production inspection confirms `explorer.exe` with `/select,"<file>"`. A real Explorer launch is appropriately left to the Task 9 manual workflow rather than the automated suite.

## Requirements review

- The exact five built-in source contracts are unchanged and localized:
  - `MiguMusicClient` → `咪咕音乐`
  - `NeteaseMusicClient` → `网易云音乐`
  - `QQMusicClient` → `QQ音乐`
  - `KuwoMusicClient` → `酷我音乐`
  - `QianqianMusicClient` → `千千音乐`
- `DEFAULT_SOURCE_IDS` and the request/result source maps are unchanged from the parent commit. A fresh adapter/SearchJobManager probe returned the same five stable IDs and Chinese display names from `/sources` metadata and job snapshots. `SearchJobSourceStatus` serializes the added `display_name` in snake_case.
- The queue adds `保存路径`. `FormatQueuePath` displays a path only for completed tasks with `file_available` and a nonempty path; other rows show `—`.
- `打开所在文件夹` is initially disabled, becomes enabled only for a selected completed available task, and selection changes only update enabled state. The tests prove that setting tasks and selecting a completed task do not launch Explorer; activation occurs only on button click, and switching to a noncompleted row prevents launching.
- Engine path handling strictly resolves a completed handle path and the configured download root before exposing completion state. An outside-root successful handle becomes `failed` with `file_not_available`, `file_path = null`, and `file_available = false`; the file endpoint reuses the same containment guard.
- Desktop path handling derives full root/file paths, obtains `Path.GetDirectoryName`, accepts the configured root or a descendant directory with a separator-aware and case-insensitive Windows comparison, and requires `File.Exists`. Production launches `explorer.exe /select,"<verified file>"`; it never sets the audio file as `ProcessStartInfo.FileName`.
- Guard coverage includes URL, unrelated UNC, outside-root traversal, missing files, noncompleted tasks, no selection, and an unselected completed row. The launcher receives no rejected candidate.
- Before `start_download`, the engine requires `expected_size + 64 MiB`, or exactly the 64 MiB minimum when expected size is unknown; the strict `<` comparison permits an exactly sufficient amount. The tests monkeypatch the boundary below sufficient and prove `start_download` is not called. Failures use stable `disk_space_low` and `磁盘空间不足。请清理下载目录所在磁盘。`, without interpolating an exception.
- No Task 6 diff line adds a token, Cookie value, Authorization header, credential, proxy password, raw song URL, or raw exception to task events/status/diagnostics/launcher arguments. Engine task events remain limited to task ID/state/byte counts/error code; open-folder failures use fixed Chinese text and do not echo a path.
- The new action is a standard WinForms `Button` named/text `打开所在文件夹` with `TabIndex=14`; the status remains nonfocusable at `TabIndex=15`. Containers and labels remain outside the tab chain. Existing regressions cover queue selection preservation across refresh and queue refresh not moving keyboard focus. Status/error changes remain visible text and use the existing UIA polite-notification path.
- Full engine tests cover Task 1 cancellation, Task 2 progress/poll behavior, Task 3 normalized errors, Task 4 diagnostics, and Task 5 redaction/rotation in addition to the new Task 6 regressions. No prior behavior regression was observed.
- Fresh environment checks confirmed Python 3.13.12, FastAPI 0.162.0, and Pydantic 2.14.2. Desktop projects use the repository-wide C# 7.3 and net48 settings, and the new source compiles under them with standard WinForms controls.
- Scope is confined to Task 6 implementation/tests/report/patch. No Cookie/proxy runtime or persistence endpoint, Task 7 UI, redistribution artifact, or unrelated application feature was added.
- The report’s exact source names, implementation description, full-suite totals, build result, compatibility, accessibility claims, and privacy claims match fresh evidence, except the selected-only queue-path wording in M1.

## Patch verification

- `git diff --check 3b43808..0521a15 -- musicdl-accessible/engine musicdl-accessible/desktop`: clean.
- `git apply --stat docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task6.patch`: 14 files changed, 598 insertions, 27 deletions.
- `git apply --check --reverse docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task6.patch`: clean.
- The patch is byte-identical to a fresh binary source diff of the same commit range. Both SHA-256 hashes are `77c18b5d6c56c397255be2af39bace9b2cab31f1088ab92d5feda47b49f632c4`.

## Fresh verification

From `musicdl-accessible/engine`, using `engine\.venv\Scripts\python.exe`:

```text
python -m pytest -q
186 passed, 1 warning in 5.54s
```

The warning is the existing FastAPI TestClient/Starlette deprecation.

From `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln -c Debug --no-restore
0 warnings, 0 errors

dotnet test WindowsCore.sln -c Debug --no-restore
Desktop.Models.Tests:        30/30 passed
Desktop.ApiClient.Tests:     25/25 passed
Desktop.Presentation.Tests: 140/140 passed
Total: 195/195 passed; 0 failed; 0 skipped
```

Combined automated total: **381 passed, 0 failed, 0 skipped**.

No application code was modified and no commit was made during this review.
