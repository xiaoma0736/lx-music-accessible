# Windows client verification record

Date: 2026-11-04

## Automated verification

- Engine pytest: PASS - 42 tests passed with Python 3.13.12 (`musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q`, exit code 0).
- Desktop build: PASS - `dotnet build WindowsCore.sln -c Debug` completed with 0 warnings and 0 errors, exit code 0.
- Desktop tests: PASS - 4 + 20 + 70 = 94 tests passed with `dotnet test WindowsCore.sln -c Debug --no-build`, exit code 0.
- Portable smoke launch: PASS with one recorded environmental retry.
- Engine process cleanup: PASS - the app and both observed engine processes exited after the main window was closed; no Uvicorn or Python engine process remained.

### Test-runtime correction

`musicdl==2.14.0` configures a user-global log handler while importing. The engine pytest root `conftest.py` now redirects only platformdirs' local AppData override to an engine-local, ignored `.pytest-localappdata` directory before dependency-touching test modules load. This keeps the suite hermetic and does not create a redistribution artifact.

### Smoke evidence

The redirected Debug executable was used directly:

`C:\Users\19658\AppData\Local\MusicDLAccessible\build\Debug\net48\MusicDLAccessible.exe`

Its generated `engineroot.txt` resolved to the isolated worktree engine root:

`D:\000\codex\.worktrees\musicdl-windows-client\musicdl-accessible\engine`

The first direct launch failed because Windows Controlled Folder Access denied the engine child permission to create the configured default download directory under `%USERPROFILE%\Music\MusicDLAccessible`. The startup form displayed `The engine exited during startup.` and the child traceback `PermissionError: [WinError 5] ... 'C:\\Users\\19658\\Music\\MusicDLAccessible'`; app PID 21788 was stopped. This environmental blocker was reported rather than hidden. The directory was created externally, and the direct launch was rerun without changing application behavior or exercising search/download.

Final smoke launch:

- App PID: 15960.
- Startup sequence evidence, observed in direct smoke startup UI: `python|Checking Python 3.13...`, `venv|Checking the existing local engine environment...`, `ready|The engine environment is ready.`.
- Readiness at 2026-11-04T09:38:28.7081622Z through `/health` with status `ok`.
- Health payload: engine version `0.1.0`, API version `v1`, musicdl version `2.14.0`.
- Main window transitioned to `MusicDLAccessible`.
- Owned engine tree before close: Python PIDs 15716 (parent 15960) and 22684 (parent 15716), running Uvicorn from the redirected engine venv.
- Closing the main window exited app PID 15960 cleanly.
- Post-exit query found no MusicDLAccessible, Uvicorn, or Python engine process.
- GUI automation was used only to close the smoke app. No search, download, cancel, retry, or screen-reader PASS was performed or claimed.

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
