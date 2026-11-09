# Task 6 Report — Chinese Source Names and Download File Management

## RED evidence (test-first)

- Added `musicdl-accessible/engine/tests/test_task6_source_names_and_downloads.py` before implementation.
- Initial focused engine run failed for the intended missing behaviors:
  - `/sources` and search-job snapshots still returned English display names.
  - Known-size and unknown-size disk-space boundaries allowed download instead of returning `disk_space_low`.
  - A completed handle path outside the download root was exposed as available.
- Initial focused desktop run failed to compile because the injectable folder-launcher/open-folder API did not exist (`CS1501` for the intended 3-argument test form constructor).
- The first behavioral desktop run also exposed a real root-boundary bug: direct children of the download root were rejected because the guard required a trailing root separator. The cause was confirmed before fixing it.

## GREEN evidence

- Focused engine regressions: `75 passed, 1 warning`.
- Focused desktop suite: `140 passed`.
- Full engine suite: `186 passed, 1 warning` (pre-existing FastAPI TestClient deprecation warning).
- Full desktop build: succeeded with `0 warnings, 0 errors`.
- Full desktop tests: `30 + 25 + 140 = 195 passed`.

## Implemented behavior

- Built-in display names are exactly `咪咕音乐`, `网易云音乐`, `QQ音乐`, `酷我音乐`, and `千千音乐`; stable source IDs are unchanged.
- `SearchJobSourceStatus` now includes `display_name`, and incremental job snapshots use the adapter-provided localized name.
- Download queue adds `保存路径`; completed verified files display their engine-provided safe path, other rows display `—`.
- Added explicit button/action `打开所在文件夹`. It is enabled only for a selected completed available task and opens Explorer with `/select`, never the audio file.
- Desktop path handling resolves full paths, derives the folder with `Path.GetDirectoryName`, accepts the configured root or a descendant folder, verifies the file exists, and uses an injected launcher in tests.
- Covered URL, unrelated UNC, outside-root, missing, and non-completed guards. Queue tests also prove selection alone does not launch and unrelated/unselected rows are not opened.
- Engine completion resolves paths strictly and rejects paths outside the resolved download root before exposing `file_path`/`file_available`.
- Before adapter download start, TaskManager probes free space for expected size + 64 MiB, or 64 MiB when unknown. Insufficient space maps through the existing Task 3 catalog to stable code `disk_space_low` and Chinese action text without raw exception content.

## Files changed

- Engine: `models.py`, `musicdl_adapter.py`, `search_jobs.py`, `tasks.py`
- Engine tests: `test_task6_source_names_and_downloads.py`, `test_search_job_manager.py`, `test_download_failure_messages.py`
- Desktop source: `MainForm.cs`, `IMainView.cs`, `MainPresenter.cs`
- Desktop tests: `FakeMainView.cs`, `KeyboardWorkflowTests.cs`, `MainFormTests.cs`, `MainPresenterTests.cs`

## Privacy and path-safety review

- No token, Cookie, Authorization value, credential, proxy password, or raw song URL was added to logs, status text, diagnostics, errors, or launcher arguments.
- Disk-space failures use catalog text only. Open-folder failures use fixed Chinese text and do not echo rejected paths.
- Engine task logs continue to record task state/IDs/byte counts/error code, not file paths or URLs.
- The queue exposes only the selected engine task’s verified path as required for file management.
- Production always launches `explorer.exe /select,"<verified file>"`; the audio file is never the process target.

## Accessibility review

- The new action is a standard WinForms `Button` with concise `AccessibleName = 打开所在文件夹`.
- It has a logical `TabIndex` after queue actions and before status; containers/labels remain outside the tab chain.
- Selection changes only update enabled state and never launch Explorer or move focus.
- Activation requires an explicit button click.
- Queue refresh preserves selection/focus under existing regressions; state/errors remain visible text plus the existing UIA polite notification path.
- Disabled buttons/menu actions retain readable text.

## Commands and results

- `python -m pytest -q tests/test_task6_source_names_and_downloads.py ...` — `75 passed, 1 warning`
- `dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj --no-restore` — `140 passed`
- `python -m pytest -q` — `186 passed, 1 warning`
- `dotnet build WindowsCore.sln --no-restore` — success, `0 warnings, 0 errors`
- `dotnet test WindowsCore.sln --no-restore` — `195 passed`

## Self-review

- Verified stable source IDs remain in request/response maps and only display names changed.
- Verified disk checks occur before `start_download` and preserve cancellation/queue flows through full regressions.
- Verified engine- and desktop-side path guards are both present rather than relying only on UI validation.
- Verified the launcher is injectable and cannot be reached by URL, unrelated UNC, outside-root, missing, or non-completed cases.
- Verified prior search cancellation/progress, error catalog, diagnostics, and logging/redaction suites remain green in the full runs.
- Patch saved to `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task6.patch`.

## Concerns

- None introduced. The only warning is the repository’s pre-existing FastAPI TestClient deprecation warning.
