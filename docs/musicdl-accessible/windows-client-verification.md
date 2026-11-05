# Windows client verification record

Date: 2026-11-05
Evidence revision: `hotfix/musicdl-runtime-log`
Hotfix scope: production runtime-log redirection, engine-local search client workspace, and tolerant numeric metadata conversion. The GUI executable was rebuilt from the merged source and used for a real search smoke test.

## Automated verification

- Engine pytest: PASS - 68 tests passed with Python 3.13.12 (`musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q` from `musicdl-accessible\engine`, exit code 0).
- Desktop build: PASS - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` completed with 0 warnings and 0 errors, exit code 0.
- Desktop tests: PASS - 4 + 20 + 79 = 103 tests passed with `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`, exit code 0.
- Repository check: PASS - `git diff --check` exited 0.

### Runtime search correction

Production searches previously failed for all sources when `musicdl` attempted to create its user-global log at `AppData\Local\zcjin\musicdl\Logs\musicdl.log`. A second failure occurred when search client working data was placed under the protected user Music folder. A third source-level failure occurred when a fractional duration such as `83.408` was passed to an integer field.

The production engine now redirects musicdl runtime data to `.musicdl-runtime`, creates its search workspace there, and converts optional numeric metadata safely. A fractional duration is no longer allowed to invalidate an entire source response.

### Search smoke evidence

The redirected Debug executable was rebuilt and launched directly:

`C:\Users\19658\AppData\Local\MusicDLAccessible\build\Debug\net48\MusicDLAccessible.exe`

- Authenticated `/health` returned `status=ok` and `musicdl_version=2.14.0`.
- Search keyword: `周杰伦`.
- Per-source result counts: Migu 2, NetEase 2, QQ 2, Kuwo 0, Qianqian 0.
- Source failures: 0.
- Main-window transition was observed as `MusicDLAccessible`.
- Zero Kuwo/Qianqian results were treated as empty result sets, not source failures.
- No download, cancel, retry, NVDA, Narrator, or screen-reader PASS was performed or claimed.

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
