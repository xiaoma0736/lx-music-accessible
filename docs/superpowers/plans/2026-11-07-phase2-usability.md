# Phase 2 Usability and Source Reliability Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement task-by-task. Steps use checkbox syntax.

**Goal:** Deliver explicit search cancellation, per-source progress, actionable errors, diagnostics/rolling logs, Chinese source names, download file management, and local encrypted Cookie/proxy configuration.

**Architecture:** Keep WinForms as the only keyboard/screen-reader surface and the FastAPI engine as the `musicdl` boundary. Add cooperative search-job cancellation, a stable error catalog, runtime diagnostics, rolling logs, in-memory Cookie/proxy runtime state, and DPAPI-encrypted desktop persistence.

**Tech Stack:** .NET Framework 4.8, C# 7.3, WinForms, HttpClient, Newtonsoft.Json, xUnit; Python 3.13, FastAPI, Pydantic v2, pytest.

## Global Constraints

- All UI-facing JSON keys remain snake_case.
- Every new protected endpoint requires `X-Engine-Token`.
- Never log or return token, Cookie values, Authorization headers, credential query strings, or proxy passwords.
- Standard WinForms controls only; C# 7.3/net48 and Python 3.13.
- Polling, list updates, diagnostics refresh, and timer events never steal focus or clear selection.
- Explicit controls/menu items/shortcuts trigger actions; background events never do.
- Stable source IDs do not change.
- Preserve blocking `/search`, incremental `/search-jobs`, downloads, portable startup, and Phase 1 accessibility behavior.
- Personal/noncommercial use; no public redistribution artifacts.

## Implementation Order

This plan is intentionally sequenced. Do not start Cookies/proxies until cancellation, progress, errors, diagnostics, logs, and download file management are merged and green.

1. Tasks 1–2: cancellation and per-source progress.
2. Tasks 3–4: error catalog and diagnostics.
3. Task 5: rolling logs and redaction.
4. Task 6: Chinese source names and download file management.
5. Tasks 7–8: Cookie and proxy configuration.
6. Task 9: final accessibility and release audit.

---

### Task 1: Engine search-job cancellation

**Files:**
- Modify: `musicdl-accessible/engine/engine/models.py`
- Modify: `musicdl-accessible/engine/engine/search_jobs.py`
- Modify: `musicdl-accessible/engine/engine/app.py`
- Create: `musicdl-accessible/engine/tests/test_search_job_cancellation.py`

**Interfaces:**
- Add job state `cancelled`.
- Add source state `cancelled`.
- Add to `SearchJobSourceStatus`: `cancel_requested: bool = False`.
- Add to `SearchJobStatus`: `cancel_requested: bool = False`.
- `SearchJobManager.cancel(search_job_id: str) -> SearchJobStatus`.
- `POST /search-jobs/{search_job_id}/cancel` returns HTTP 202 with `SearchJobStatus`.

**Required behavior:**
- Cancelling a missing job raises existing `not_found` error.
- Queued sources become `cancelled` immediately.
- Searching sources remain `searching`, but receive `cancel_requested = true`.
- When a source future finishes after cancellation, discard results, mark it `cancelled`, and add no result count.
- Unknown or already-cancelled source requests are discarded.
- When every requested source reaches a terminal state and cancellation was requested, job state becomes `cancelled`.
- Completed/failed source results already accumulated remain visible, but late successful results are not appended.
- A cancelled job is terminal and is not reported as completed.

**Test-first examples:**

```python
def test_cancel_marks_queued_sources_cancelled():
    status = manager.cancel(created.search_job_id)
    assert status.state == "cancelled"
    assert all(source.status == "cancelled" for source in status.sources)
```

```python
def test_running_source_is_discarded_after_cancel_request():
    manager.cancel(created.search_job_id)
    release.set()
    wait_for(lambda: manager.get(created.search_job_id).state == "cancelled")
    status = manager.get(created.search_job_id)
    assert status.result_count == 0
    assert all(source.cancel_requested for source in status.sources)
```

**Steps:**
- [ ] Write cancellation manager tests.
- [ ] Verify they fail with missing state/method.
- [ ] Implement manager cancellation and terminal transitions.
- [ ] Add authenticated API route and tests.
- [ ] Run `python -m pytest -q`; expect all pass.
- [ ] Commit: `feat(engine): cancel incremental search jobs`.

---

### Task 2: Desktop cancellation and per-source progress list

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.Models/SearchModels.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/IMainView.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs`
- Modify/add tests under `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/`

**Interfaces:**
```csharp
public sealed class SearchJobSourceStatus
{
    [JsonProperty("cancel_requested")] public bool CancelRequested { get; set; }
    [JsonProperty("display_name")] public string DisplayName { get; set; } = "";
}

public sealed class SearchJobStatus
{
    [JsonProperty("cancel_requested")] public bool CancelRequested { get; set; }
}

Task<SearchJobStatus> CancelSearchJobAsync(string searchJobId, CancellationToken cancellation);
```

Presenter:
```csharp
public bool CanCancelSearch { get; }
public Task<bool> CancelSearchAsync();
```

View:
```csharp
void SetSourceProgress(IReadOnlyList<SourceProgressItem> progress);
event EventHandler CancelSearchRequested;
```

**UI behavior:**
- Add `取消搜索` to `操作(&O)` with `Ctrl+Shift+C`.
- Add a read-only `ListView` named `音源进度` before `搜索结果`.
- Columns: `音源`, `状态`, `结果数`, `说明`.
- Map states:
  - queued -> `排队中`
  - searching -> `搜索中`
  - completed -> `已完成`
  - failed -> `失败`
  - cancelled -> `已取消`
- Display localized source `DisplayName`; fall back to stable `Source`.
- While cancellation is requested, running status becomes `取消中`.
- Cancellation request sets status `已请求取消搜索。`.
- Final cancelled status uses the design wording.
- Timer stops when `IsSearchRunning` is false.
- Polling updates progress and result lists without focus or selection changes.
- Disabled cancel control remains readable.

**Steps:**
- [ ] Add model/client tests for snake_case and escaped job ID.
- [ ] Add FakeEngineClient cancellation support.
- [ ] Write Presenter/MainForm tests for request, status, progress rows, disabled state, and focus preservation.
- [ ] Verify tests fail.
- [ ] Implement model/client/Presenter/view changes.
- [ ] Run focused Presentation tests, full build, and full .NET tests.
- [ ] Commit: `feat(windows): cancel searches and show source progress`.

---

### Task 3: Stable error catalog

**Files:**
- Create: `musicdl-accessible/engine/engine/error_catalog.py`
- Modify: `musicdl-accessible/engine/engine/errors.py`
- Modify: `musicdl-accessible/engine/engine/tasks.py`
- Modify: `musicdl-accessible/engine/engine/app.py`
- Create: `musicdl-accessible/desktop/src/Desktop.Models/ErrorCatalog.cs`
- Modify Presenter error handling
- Add engine and desktop tests

**Engine catalog:**
```python
class ErrorCategory(str, Enum):
    network_unavailable = "network_unavailable"
    download_directory_access_denied = "download_directory_access_denied"
    engine_not_ready = "engine_not_ready"
    source_requires_cookie = "source_requires_cookie"
    source_unavailable = "source_unavailable"
    source_no_results = "source_no_results"
    disk_space_low = "disk_space_low"
    file_name_invalid = "file_name_invalid"
    upstream_changed = "upstream_changed"
    unknown = "unknown"
```

Function:
```python
def normalize_failure(message: str) -> tuple[str, str]:
    """Return stable code and actionable Chinese message."""
```

Detection examples:
- `PermissionError`, `[Errno 13]`, `Access is denied`, `拒绝访问` -> directory access.
- `HTTPError`, `ConnectError`, `TimeoutError`, `RemoteProtocolError` -> network/source unavailable.
- `disk full`, `(errno 28)` -> disk space low.
- `Cookie`, `403`, `need login` -> source requires cookie only when source clearly requires it.
- No result -> source no results, not failure.

Rules:
- Do not include stack traces or raw credentials.
- Keep original technical details in engine logs after redaction.

Desktop catalog maps the same stable codes to Chinese text and keeps unknown exceptions type-only.

**Steps:**
- [ ] Write Python catalog tests for every category.
- [ ] Wire search/download failures through the catalog.
- [ ] Add `ActionableError` desktop model and Presenter tests.
- [ ] Verify failures first; implement.
- [ ] Run engine and .NET suites.
- [ ] Commit: `feat: normalize musicdl errors for accessible display`.

---

### Task 4: Engine diagnostics and desktop diagnostics dialog

**Files:**
- Create: `musicdl-accessible/engine/engine/diagnostics.py`
- Modify: `musicdl-accessible/engine/engine/app.py`
- Modify: `musicdl-accessible/desktop/src/Desktop.Models/DiagnosticsModels.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`
- Create: `musicdl-accessible/desktop/src/Desktop.UI/Forms/DiagnosticsForm.cs`
- Create tests

**Endpoint:**
```http
GET /diagnostics
```

Required snake_case fields:
```text
engine_version
api_version
musicdl_version
python_version
python_executable
platform
engine_pid
engine_uptime_seconds
engine_root
download_directory
download_directory_writable
search_work_directory
search_work_directory_writable
upstream_project
upstream_locked_version
source_count
cookie_source_count
proxy_configured
```

Privacy rules:
- No token, Cookie, proxy credentials, raw environment, or Authorization headers.
- Writability probes create and delete one uniquely named temporary file.
- Probe failures report false, not raw exceptions.

Desktop dialog:
- Tools menu: `引擎诊断`.
- Read-only multiline text.
- `复制诊断信息`.
- `关闭`.
- `AccessibleName = 引擎诊断`.
- Standard `Copy` uses normalized diagnostic text.

**Steps:**
- [ ] Test API auth, contract, no secrets, and writable probes.
- [ ] Add desktop model/client tests.
- [ ] Implement endpoint/client.
- [ ] Add non-visible dialog tests for formatting and clipboard state.
- [ ] Run all suites.
- [ ] Commit: `feat: add accessible engine diagnostics`.

---

### Task 5: Local rolling logs and redaction

**Files:**
- Create: `musicdl-accessible/engine/engine/logging_setup.py`
- Create: `musicdl-accessible/engine/engine/redaction.py`
- Modify: `musicdl-accessible/engine/engine/app.py`
- Modify: `musicdl-accessible/engine/engine/search_jobs.py`
- Modify: `musicdl-accessible/engine/engine/tasks.py`
- Add log-path fields to diagnostics
- Add UI `打开日志文件夹` action
- Create tests

**Log location:**
```text
<engine-root>/.musicdl-runtime/logs/musicdl-accessible.log
```

Configuration:
- `RotatingFileHandler`
- `maxBytes = 1048576`
- `backupCount = 5`
- UTF-8

Events:
```text
engine.started
engine.download_directory_fallback
search.job_created
search.job_cancel_requested
search.job_finished
download.task_created
download.task_finished
settings.updated
diagnostics.requested
```

Redaction:
- Remove token values from message and URL query.
- Remove Cookie headers and Cookie body values.
- Replace query values with `REDACTED`, preserving parameter names.
- Never log full Authorization or Cookie headers.

Diagnostics adds:
```text
log_directory
log_file_path
```

UI:
- Diagnostics dialog adds `打开日志文件夹`.
- Launch Explorer on the folder path.
- Do not automatically open the log file.

**Steps:**
- [ ] Test redaction for token, Cookie, Authorization, and URL query.
- [ ] Test rotation setup and writable directory.
- [ ] Add engine event logging without secrets.
- [ ] Expose log path in diagnostics.
- [ ] Add accessible UI action and tests.
- [ ] Run all suites.
- [ ] Commit: `feat: add redacted rolling logs`.

---

### Task 6: Chinese source names and download file management

**Files:**
- Modify: `musicdl-accessible/engine/engine/musicdl_adapter.py`
- Modify: `musicdl-accessible/engine/engine/search_jobs.py`
- Modify: `musicdl-accessible/engine/engine/models.py`
- Modify: `musicdl-accessible/engine/engine/tasks.py`
- Modify queue UI and Presenter
- Modify/add tests

**Source names:**
```text
MiguMusicClient -> 咪咕音乐
NeteaseMusicClient -> 网易云音乐
QQMusicClient -> QQ音乐
KuwoMusicClient -> 酷我音乐
QianqianMusicClient -> 千千音乐
```

Download management behavior:
- Queue adds `保存路径` column.
- A selected completed download enables `打开所在文件夹`.
- Resolve the completed file and require it to remain inside the configured download root.
- Open Explorer selecting the file; do not launch the audio file.
- Before starting a download, probe writable disk space:
  - expected size + 64 MiB when size known;
  - 64 MiB when size unknown.
- Insufficient space returns code `disk_space_low` with readable Chinese text.

**Steps:**
- [ ] Test localized display names in `/sources` and job snapshots.
- [ ] Test queue path display and folder-opening guard rails.
- [ ] Test disk-space failure.
- [ ] Implement backend/UI behavior.
- [ ] Run all suites.
- [ ] Commit: `feat(windows): localize sources and manage completed downloads`.

---

### Task 7: Encrypted source Cookie management

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Desktop.UI.csproj`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Settings/AppSettingsStore.cs`
- Create: `musicdl-accessible/desktop/src/Desktop.UI/Security/ProtectedSettings.cs`
- Create: `musicdl-accessible/desktop/src/Desktop.UI/Forms/SourceCookieForm.cs`
- Modify Presenter/Client
- Modify engine adapter/runtime/app and tests

**Desktop persistence:**
- Add `EncryptedSourceCookies` string.
- Store a DPAPI CurrentUser-protected UTF-8 JSON dictionary.
- Use `System.Security.Cryptography.ProtectedData`.
- Key format: stable source ID -> Cookie string.
- Never persist plaintext Cookies.
- Never place Cookie values in logs, diagnostics, or API responses.

**Engine runtime:**
```http
PUT /runtime/source-cookies
```

Request:
```json
{"cookies":{"QQMusicClient":"user-provided-cookie"}}
```

Behavior:
- Authenticated.
- Engine stores Cookies only in memory.
- Values are never returned.
- Updating Cookies clears cached clients for affected sources.
- Subsequent searches use Cookies.
- Diagnostics reports only `cookie_source_count`.

Desktop UI:
- Tools menu: `Cookie 设置`.
- Masked multiline input for QQ音乐.
- `保存 Cookie`, `清除全部`, `关闭`.
- Accessible explanation that Cookies remain on this computer.
- Empty input clears a source Cookie.

**Steps:**
- [ ] Test DPAPI round trip on Windows.
- [ ] Test malformed encrypted payload falls back safely.
- [ ] Test engine accepts Cookies without echoing them.
- [ ] Test cached clients are invalidated.
- [ ] Test UI never stores or logs plaintext.
- [ ] Run all suites.
- [ ] Commit: `feat(windows): add encrypted source cookie settings`.

---

### Task 8: Optional encrypted proxy configuration

**Files:**
- Modify settings/security/UI
- Modify engine runtime/adapter/app
- Create/update tests

**Desktop persistence:**
- Add `EncryptedProxyConfiguration`.
- DPAPI CurrentUser-protected UTF-8 JSON.
- Fields:
```text
mode
host
port
username
password
```

Validation:
- `mode` is `none`, `http`, or `socks5`.
- `none` clears proxy.
- `http`/`socks5` require host and valid port 1–65535.
- Password is never persisted unencrypted.

**Engine endpoint:**
```http
PUT /runtime/proxy
```

Rules:
- Authenticated.
- Stored only in engine memory.
- Never echoed in diagnostics or API.
- Cached source clients are invalidated.
- UI reports `代理设置将在重启应用后生效。`
- Diagnostics reports only `proxy_configured`.

**Steps:**
- [ ] Validate and encrypt proxy settings.
- [ ] Test DPAPI round trip and malformed payload.
- [ ] Test engine runtime route privacy.
- [ ] Test client invalidation and diagnostics count.
- [ ] Add accessible dialog and stable Tab order.
- [ ] Run all suites.
- [ ] Commit: `feat(windows): add optional encrypted proxy settings`.

---

### Task 9: Phase 2 accessibility, documentation, and release audit

**Files:**
- Modify: `docs/musicdl-accessible/windows-keyboard-accessibility.md`
- Modify: `docs/musicdl-accessible/windows-core-mvp-audit.md`
- Create/update phase verification record
- Update README/help text if needed

**Manual checks:**
- NVDA: startup, diagnostics, Cookie dialog, search, progress list, cancellation, download, open folder.
- Narrator: repeat the NVDA workflow.
- Keyboard-only: complete every Phase 2 action without mouse.
- Shortcut checks, including `Ctrl+Shift+C`.
- High Contrast.
- 100/125/150% DPI.
- Log privacy review.
- Diagnostics privacy review.
- Real multi-source search/cancel/download regression.

**Release criteria:**
- Every automated suite passes.
- Every manual check has PASS evidence or an explicit blocker.
- No secret appears in diagnostics, logs, settings plaintext, or UI.
- No focus/selection regressions.
- No public redistribution artifact is created.
- Documentation records known source limitations.

**Steps:**
- [ ] Update keyboard map.
- [ ] Update accessibility audit.
- [ ] Run all automated suites.
- [ ] Complete and record manual checks.
- [ ] Fix any blocker and repeat affected checks.
- [ ] Commit: `docs: record phase 2 accessibility audit`.

---

## Final Phase 2 Checklist

- [ ] Search jobs can be explicitly cancelled.
- [ ] Late results after cancellation are discarded.
- [ ] Per-source progress is readable and localized.
- [ ] Failures use stable codes and Chinese action text.
- [ ] Raw exceptions are not exposed in UI.
- [ ] Diagnostics omits all secrets.
- [ ] Logs redact credentials and rotate locally.
- [ ] Built-in source names are Chinese.
- [ ] Completed downloads expose a safe folder-opening action.
- [ ] Disk-space failures are readable.
- [ ] Cookies use DPAPI and remain engine-memory-only.
- [ ] Proxy settings use DPAPI and remain engine-memory-only.
- [ ] Existing Phase 1 search/download/accessibility workflows pass.
- [ ] Manual NVDA/Narrator/keyboard/High Contrast/DPI checks are recorded.
