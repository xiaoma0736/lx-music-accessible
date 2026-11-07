# Windows client verification record

Date: 2026-11-05
Evidence revision: `hotfix/search-latency`
Hotfix scope: concurrent selected-source searches, a five-minute desktop engine search timeout, and a visible/searchable long-running status.

## Automated verification

- Engine pytest: PASS - 69 tests passed with Python 3.13.12 (`musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q` from `musicdl-accessible\engine`, exit code 0).
- Desktop build: PASS - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` completed with 0 warnings and 0 errors, exit code 0.
- Desktop tests: PASS - 4 + 21 + 80 = 105 tests passed with `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`, exit code 0.
- Repository check: PASS - `git diff --check` exited 0.

### Search latency correction

The engine previously searched each selected source sequentially. The desktop HttpClient also used its default 100-second timeout, so a real multi-source search could return `连接失败：引擎未响应。` while the engine continued working.

The real adapter now searches selected sources concurrently, keeps per-source failure isolation, and protects cached-client creation with a lock. The desktop search timeout is five minutes. While a search is active, status now reads `正在搜索，最多可能需要约 5 分钟。`.

### Search smoke evidence

The rebuilt executable was launched directly and authenticated `/health` returned `status=ok` with `musicdl_version=2.14.0`.

Search keyword: `周杰伦`
Per-source limit: 5

- Wall time: 200.3 seconds.
- Migu: 5 results.
- NetEase: 5 results.
- QQ: 5 results.
- Kuwo: 0 results.
- Qianqian: 0 results.
- Source failures: 0.
- Main-window transition: observed as `MusicDLAccessible`.

No download, cancel, retry, NVDA, Narrator, or screen-reader PASS was performed or claimed.

## 2026-11-06 search-job streaming verification

Evidence revision: `feature/search-job-streaming`

### Automated verification

- Engine pytest: PASS - 82 tests passed in 6.64s with Python 3.13.12 (`.venv\Scripts\python.exe -m pytest` from `musicdl-accessible\engine`, exit code 0).
- Desktop build: PASS - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` completed with 0 warnings and 0 errors, exit code 0.
- Desktop tests: PASS - 12 + 23 + 100 = 135 tests passed with `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`, exit code 0.
- Focused Presentation suite before full verification: PASS - 100/100 tests passed.
- `git diff --check`: exit code 0.

### Streaming GUI smoke

The executable was closed before rebuilding, then launched from the Debug build. PIDs were:

- App: `MusicDLAccessible.exe` PID 22356.
- Owned engine process tree: venv Python PID 23728 and its base Python PID 24988 running `-m uvicorn engine.app:create_app --factory --host 127.0.0.1 --port 8765`.
- Authenticated `GET /health`: PASS; response `status=ok`, `musicdl_version=2.14.0`.

Search keyword: `周杰伦`; enabled sources: 5; per-source limit: 10; no downloads were triggered.

The keyword was entered into the real app through `WM_SETTEXT`, and search was activated with `BM_CLICK` on the app's real Search button. Managed UIA patterns for the WinForms edit/button were unavailable, so the smoke used native Win32 control messages plus UIA observation for status and focus. This remained a real GUI activation and did not invoke a search API directly.

Observed UI status while the job was still running:

| Elapsed | Status | ListView rows | Keyboard focus |
|---:|---|---:|---|
| 0.07s | `正在搜索：0/5 个音源完成，已找到 0 条结果。` | 0 | URL control, runtime `42:46926938` |
| 14.03s | `正在搜索：1/5 个音源完成，已找到 10 条结果。` | native list not sampled here | URL control, runtime `42:46926938` |
| 14.95s | `正在搜索：2/5 个音源完成，已找到 10 条结果。` | native list not sampled here | URL control, runtime `42:46926938` |
| 16.22s | `正在搜索：3/5 个音源完成，已找到 20 条结果。` | native list not sampled here | URL control, runtime `42:46926938` |
| 19.01s | `正在搜索：4/5 个音源完成，已找到 30 条结果。` | 30 by `LVM_GETITEMCOUNT` while one source ran | URL control, runtime `42:46926938` |
| 121.01s | `搜索完成：5/5 个音源完成，找到 40 条结果。` | 40 by `LVM_GETITEMCOUNT` | URL control, runtime `42:46926938` |

Incremental display: PASS. The result count increased before completed state, and `LVM_GETITEMCOUNT` reported 30 while the fifth source was still running. Focus: PASS - UIA reported the same focused URL control at every sample, including completion; polling did not move focus. Selection: PASS - no rows were selected, and selection remained empty through completion; automated WinForms tests additionally cover preservation of a selected SongId while appending. The managed UIA tree exposed only the ListView header, not row elements, so row counts were verified with the native ListView item-count message.

Additional per-source evidence came from the authenticated streaming API after the GUI search, using the same keyword and source/limit configuration. Known job ID `5293566015a44f4587d2540eebd134a5` completed in about 74 seconds:

- Migu: 10 results, completed, no failure.
- NetEase: 10 results, completed, no failure.
- QQ: 10 results, completed, no failure.
- Kuwo: 10 results, completed, no failure.
- Qianqian: 0 results, completed, no failure.
- Total: 40 results. Source failures: 0.

Cleanup: PASS - `MusicDLAccessible.exe` PID 22356 was closed gracefully. After cleanup, no MusicDLAccessible or musicdl engine/Uvicorn/Python process remained.

No NVDA, Narrator, keyboard-only, High Contrast, or DPI accessibility PASS was personally observed in this run.

### 2026-11-06 re-review focus correction

The completed/error polling path now uses `CompleteOperationWithoutFocus` instead of directly setting `IsBusy = false`. The form clears busy state and menus but explicitly suppresses restoration of the control saved before the search began. Ordinary operations continue to use normal busy completion and may restore focus.

A rebuilt executable was launched directly as PID 25376. Its owned engine process tree included Python PIDs 12904 and 23532. Authenticated health readiness was established before search.

Automated verification after the correction: engine 82 passed; desktop build 0 warnings/errors; desktop tests 138 passed (12 + 23 + 103).

A real `周杰伦` search was activated in the app. While the job was running, focus was moved from the URL control (handle `46402468`) to the token control (handle `790596`). The completed poll left focus on the same token control; post-completion UIA observed process 25376, handle `790596`. Two seconds later, status/list/focus remained unchanged.

Observed streaming timeline:

| Elapsed | Status | ListView rows |
|---:|---|---:|
| 12.45s | `正在搜索：1/5 个音源完成，已找到 0 条结果。` | 0 |
| 13.23s | `正在搜索：2/5 个音源完成，已找到 10 条结果。` | 10 |
| 16.37s | `正在搜索：3/5 个音源完成，已找到 20 条结果。` | 20 |
| 40.39s | `正在搜索：4/5 个音源完成，已找到 30 条结果。` | 30 |
| 89.43s | `搜索完成：5/5 个音源完成，找到 40 条结果。` | 40 |

Incremental result display, final result count, and timer-stop behavior PASSed; the focused automated test asserts `SearchTimerForTests.Enabled` is false after completed polling. No downloads were requested. The app PID 25376 was closed gracefully, and no MusicDLAccessible or musicdl engine/Uvicorn/Python process remained.

## 2026-11-06 final-review search streaming fixes

Evidence revision: `feature/search-job-streaming` final-review fixes (HEAD before commit: `7f83624`).

### Automated verification

- Focused engine manager tests: PASS - 9/9 passed (`& .venv\Scripts\python.exe -m pytest -q tests\test_search_job_manager.py`, exit code 0).
- Focused Presentation/MainForm tests: PASS - 71/71 passed (`dotnet test Desktop.Presentation.Tests.csproj -c Debug --filter "FullyQualifiedName~MainPresenterTests|FullyQualifiedName~MainFormTests"`, exit code 0).
- Full engine suite: PASS - 83 passed, 1 pre-existing FastAPI TestClient deprecation warning (`& .venv\Scripts\python.exe -m pytest -q` from `musicdl-accessible\engine`, exit code 0).
- Desktop build: PASS - 0 warnings, 0 errors (`dotnet build WindowsCore.sln -c Debug`, exit code 0).
- Desktop tests: PASS - 12 + 23 + 106 = 141 passed (`dotnet test WindowsCore.sln -c Debug --no-build`, exit code 0).
- `git diff --check`: PASS - exit code 0.
- TDD red evidence: the new post-adapter manager test failed because the job stayed running (`1 failed`); the new running-failure and repeated-search-notification tests failed with 3 failures before the production changes. They passed after the fixes.

### Search smoke evidence

A clean launch of the rebuilt executable used PID 24172 and owned the local engine process tree. `GET /health` passed with `status=ok`, `musicdl_version=2.14.0`. Keyword was `周杰伦`; all five enabled sources and limit 10 were used; no download action was requested.

The keyword was entered with `WM_SETTEXT` and Search was activated with `BM_CLICK` on the real app controls. Status text was read with `WM_GETTEXT`; result rows were read with `LVM_GETITEMCOUNT`; focus was sampled with UIA.

| Elapsed | Status | ListView rows | Focus runtime ID |
|---:|---|---:|---|
| 0.29s | `正在搜索：0/5 个音源完成，已找到 0 条结果。` | 0 | `42:131438` |
| 13.23s | `正在搜索：1/5 个音源完成，已找到 10 条结果。` | 10 | `42:131438` |
| 15.09s | `正在搜索：2/5 个音源完成，已找到 20 条结果。` | 20 | `42:131438` |
| 16.13s | `正在搜索：3/5 个音源完成，已找到 20 条结果。` | 20 | `42:131438` |
| 19.04s | `正在搜索：4/5 个音源完成，已找到 30 条结果。` | 30 | `42:131438` |
| 58.13s | `搜索完成：5/5 个音源完成，找到 40 条结果。` | 40 | `42:131438` |

Incremental result display PASS: rows increased 0 → 10 → 20 → 30 before the completed status. Poll completion focus PASS: the same focused element runtime ID remained across completion. The automated `Search_timer_polls_incrementally_and_stops_after_completion` MainForm test directly verifies the search timer is disabled after completion. App PID 24172 was closed gracefully in 0.58 seconds; afterward no `MusicDLAccessible.exe` or owned `python.exe`/Uvicorn process remained. The checked desktop settings were restored to their pre-smoke values.

This smoke had no real source failures, so it did not itself exercise a running job with failure data. That exact running wording and failure-suffix exclusion are covered deterministically by `Running_poll_with_failed_source_excludes_failure_suffix`; completed failure naming remains covered by `Completed_poll_with_failures_includes_source_names`.

Managed UIA subscribed to `AutomationElement.NotificationEvent` on the app subtree. It received zero notification events even though the app code attempted notifications; therefore this GUI run could not externally count runtime notification attempts. The required attempt suppression is covered by MainForm tests: three identical running polls increased status attempts from one baseline by only 1, while changed progress increased it to 2 and visible status always matched the polled value. This runtime UIA event observability remains a concern and was not manually verified with NVDA/Narrator.

No downloads were triggered. NVDA, Narrator, keyboard-only, High Contrast, and DPI checks remain PENDING.

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.

## Download directory and encoding hotfix - 2026-11-07

### Root causes found

1. Windows Controlled Folder Access allowed normal shell writes to `Music\MusicDLAccessible` but denied the engine's Python process. It also denied writes to `LocalAppData\MusicDLAccessible`.
2. The default download directory therefore had to be probed at engine startup, with a writable engine-local fallback persisted in settings.
3. Search metadata normalized file extensions as `.flac` and `.mp3`, but `musicdl` download filtering expects `flac` and `mp3`. This caused every real task to be filtered out before download.
4. A download worker subprocess also failed when console encoding could not represent certain progress characters.

### Fixes

- Probe the configured download directory with the actual engine Python process.
- If denied, switch settings to `<engine-root>\downloads` and save the fallback.
- Convert filesystem permission failures into an actionable Chinese error with directory-change and Windows Security guidance.
- Force the download worker to use UTF-8 and Python UTF-8 mode.
- Remove the leading dot before passing audio extensions to `musicdl`.

### Verification

- Engine pytest: PASS - 86 tests passed.
- Desktop build: PASS - 0 warnings, 0 errors.
- Desktop tests: PASS - 146 tests passed (12 Models + 23 ApiClient + 111 Presentation).
- Real download smoke: PASS.
  - Source: `NeteaseMusicClient`.
  - Task completed at 100%.
  - Bytes written: 32,084,167.
  - Expected size: 31,819,259 bytes.
  - File exists at `D:\000\codex\musicdl-accessible\engine\downloads\NULL - 346b3874-b694-47dc-b0ec-47c25516c2f2-NeteaseMusicClient.flac`.
  - Effective engine download directory: `D:\000\codex\musicdl-accessible\engine\downloads`.
  - App closed cleanly and no app/Uvicorn/Python processes remained.
