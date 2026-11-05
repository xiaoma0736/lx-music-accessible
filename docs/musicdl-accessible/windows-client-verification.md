# Windows client verification record

Date: 2026-11-05
Evidence revision: `hotfix/engine-first-run`
Hotfix scope: first-run engine bootstrap, explicit Python package discovery, configurable/default PyPI mirror, and isolated pip wheel building. The application/UI code was not changed, and the GUI smoke was rerun against the current redirected Debug build.

## Automated verification

- Engine pytest: PASS - 54 tests passed with Python 3.13.12 (`musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q` from `musicdl-accessible\engine`, exit code 0).
- Desktop build: PASS - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` completed with 0 warnings and 0 errors, exit code 0.
- Desktop tests: PASS - 4 + 20 + 79 = 103 tests passed with `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`, exit code 0.
- Portable smoke launch: PASS - the current executable reached the main window and authenticated engine health.
- Engine process cleanup: PASS - the app exited cleanly and no remaining app, Uvicorn, or engine preparation process was found.

### First-run bootstrap correction

The first launch was blocked by three isolated conditions:

1. Both an orphaned and current pip chain attempted to use the default PyPI index, which was unreachable through the current network path and left concurrent installation processes.
2. Setuptools automatic package discovery saw runtime top-level directories such as `downloads` and a temporary directory, so installation of the local engine failed with a multiple-top-level-packages error.
3. Building the pinned transitive dependency `construct==2.8.8` attempted to use the shared pip wheel cache under AppData and received `WinError 5`.

The correction uses explicit package discovery for only `engine` and `scripts`, selects a reachable index by default while honoring `PIP_INDEX_URL`, disables the shared pip cache for portable installs, and keeps ordinary pytest temporary output isolated. After the fix, the real preparation command completed successfully, installed `musicdl==2.14.0`, and reported `ready`.

### Hotfix smoke evidence

The redirected Debug executable was used directly:

`C:\Users\19658\AppData\Local\MusicDLAccessible\build\Debug\net48\MusicDLAccessible.exe`

Its generated `engineroot.txt` resolved to the merged repository engine root:

`D:\000\codex\musicdl-accessible\engine`

Current hotfix launch:

- App PID: 26684.
- Authenticated `/health` returned HTTP 200 with `status=ok`, `musicdl_version=2.14.0`, and `engine_version=0.1.0`.
- Main-window transition was observed as `MusicDLAccessible`.
- Closing the main window exited app PID 26684 cleanly.
- Post-exit query found no remaining MusicDLAccessible, Uvicorn, Python engine, or engine preparation process.
- No search, download, cancel, retry, or screen-reader PASS was performed or claimed.

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
