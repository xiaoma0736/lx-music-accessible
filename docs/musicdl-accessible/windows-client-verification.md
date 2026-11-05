# Windows client verification record

Date: 2026-11-05
Evidence revision: `f2239be552085d49af3a46fa824a274b261bfc1f`
Follow-up scope: verification configuration, audit evidence, and whitespace cleanup. The reviewed post-fix GUI smoke is carried forward from commit `f2239be`; this follow-up does not change the executable or application/runtime code.

## Automated verification

- Engine pytest: PASS - 50 tests passed with Python 3.13.12 (`musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q` from `musicdl-accessible\engine`, exit code 0).
- Desktop build: PASS - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` completed with 0 warnings and 0 errors, exit code 0.
- Desktop tests: PASS - 4 + 20 + 79 = 103 tests passed with `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`, exit code 0.
- Portable smoke launch: PASS after the startup fix. Controlled Folder Access did not block the post-fix smoke or require a retry.
- Engine process cleanup: PASS - the app and both observed engine processes exited after the main window was closed; no remaining app or engine process was found.

### Test-runtime correction

`musicdl==2.14.0` configures a user-global log handler while importing. The engine pytest root `conftest.py` redirects platformdirs' local AppData override to an engine-local, ignored `.pytest-localappdata` directory before dependency-touching test modules load. pytest also uses an isolated ignored `.pytest-temp` base so ordinary runs do not create `pytest-of-*` in the worktree. This keeps the suite hermetic and does not create a redistribution artifact.

### Post-fix smoke evidence

Evidence source: commit `f2239be`. The executable and application/runtime code are unchanged by this verification/whitespace-only follow-up, so the GUI smoke is not relaunched.

The redirected Debug executable was used directly:

`C:\Users\19658\AppData\Local\MusicDLAccessible\build\Debug\net48\MusicDLAccessible.exe`

Its generated `engineroot.txt` resolved to the isolated worktree engine root:

`D:\000\codex\.worktrees\musicdl-windows-client\musicdl-accessible\engine`

Post-fix direct launch:

- App PID: 22208.
- App remained paintable while engine preparation/startup ran asynchronously.
- Readiness was confirmed through authenticated `/health`; the response returned HTTP 200.
- Main-window transition was observed as `MusicDLAccessible`.
- Owned engine tree before close: Python PIDs 26088 and 26184, running Uvicorn from the redirected engine venv.
- Closing the main window exited app PID 22208 cleanly.
- Post-exit query found no remaining MusicDLAccessible, Uvicorn, or Python engine process.
- Controlled Folder Access did not block this post-fix launch; no retry was needed.
- The GUI was closed only to end the smoke. No search, download, cancel, retry, or screen-reader PASS was performed or claimed.

Historical pre-fix environmental retry retained for honesty: an earlier pre-fix launch failed when Controlled Folder Access denied creation of `%USERPROFILE%\Music\MusicDLAccessible`; the blocker was disclosed, the directory was created externally, and the older smoke was rerun. That older launch is superseded by the post-fix evidence above.

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
