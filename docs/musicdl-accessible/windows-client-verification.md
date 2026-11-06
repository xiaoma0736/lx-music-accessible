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

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
