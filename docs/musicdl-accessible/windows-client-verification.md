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

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
