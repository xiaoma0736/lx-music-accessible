# Phase 2 Usability and Source Reliability Design

Date: 2026-11-07
Status: Approved direction; implementation plan follows separately.
Scope: Windows desktop application and local Python engine.
Baseline: Phase 1 search/download MVP, incremental search jobs, portable engine startup, and real download verification are complete.

## 1. Goals

Phase 2 improves daily reliability and user understanding without turning the application into a public distribution.

The phase will deliver:

1. Explicit search cancellation.
2. Per-source search progress details.
3. Human-readable failure messages.
4. A diagnostics page.
5. Local rolling logs with privacy redaction.
6. Chinese display names for built-in music sources.
7. Completed-download file management.
8. Basic cookie management for sources that require cookies.
9. Optional proxy configuration.

## 2. Non-goals

- No public installer or redistribution.
- No automatic upstream upgrade.
- No playlist management in this phase.
- No playback.
- No cloud synchronization.
- No account login beyond user-supplied cookies.
- No claim of support for every upstream source.

## 3. Search cancellation

### Current limitation

`SearchJobManager` runs each selected source in a worker. A slow source forces the whole search job to remain running until it returns.

### Design

Add cooperative cancellation to search jobs.

New job state:

```text
cancelled
```

New source states:

```text
queued
searching
completed
failed
cancelled
```

New endpoint:

```http
POST /search-jobs/{search_job_id}/cancel
```

Response: HTTP 202 with the current search-job status.

Behavior:

- Cancelling marks all queued sources as `cancelled`.
- Sources already `searching` enter a `cancel_requested` condition.
- The engine cannot safely kill a Python worker thread, so a running network request may continue briefly.
- Results arriving after cancellation are discarded.
- Once every future finishes, the job becomes `cancelled`.
- A cancelled job remains distinct from completed and failed jobs.

UI behavior:

- Add an explicit `取消搜索` button.
- Bind it to `Ctrl+Shift+C` or a discoverable menu item.
- Disable it while no search is running.
- On cancellation, status reads:

```text
已请求取消搜索。
```

After all workers finish:

```text
搜索已取消：{completed}/{total} 个音源完成，已找到 {result_count} 条结果。
```

The button and timer never move keyboard focus.

## 4. Per-source progress details

The engine already exposes per-source status, but the desktop UI only summarizes it.

Add a read-only ListView to the search view:

```text
音源进度
```

Columns:

```text
音源
状态
结果数
说明
```

Example states:

```text
排队中
搜索中
已完成
失败
已取消
取消中
```

The control:

- has `AccessibleName = 音源进度`;
- appears after keyword/source selection and before search results;
- is one explicit Tab stop;
- updates only text/list items during polling;
- does not call Select, Focus, or EnsureVisible from polling;
- preserves keyboard focus and selected result rows.

The existing aggregate status remains for quick screen-reader feedback.

## 5. Human-readable error handling

Create an engine-side error-normalization module used by search, download, settings, and runtime APIs.

Categories:

```text
network_unavailable
download_directory_access_denied
engine_not_ready
source_requires_cookie
source_unavailable
source_no_results
disk_space_low
file_name_invalid
upstream_changed
unknown
```

Rules:

- Preserve a stable machine-readable `code`.
- Present a readable Chinese `message`.
- Include a short suggested action where appropriate.
- Do not include stack traces.
- Do not include token, Cookie, Authorization headers, or credential query parameters.
- Do not claim a source is broken when it merely returned no results.

Examples:

```text
网络连接不可用。请检查网络或代理设置后重试。
下载目录访问被 Windows 拒绝。请在设置中选择其他目录。
该音源需要 Cookie。请打开 Cookie 设置并填写有效 Cookie。
音源暂时不可用。可以稍后重试或选择其他音源。
该关键词在此音源没有返回结果。
磁盘空间不足。请清理下载目录所在磁盘。
```

The desktop presenter maps transport and HTTP failures through the same catalog. Unknown exceptions remain type-only and never expose raw exception text.

## 6. Diagnostics page

Add `GET /diagnostics` behind engine authentication.

Response fields use snake_case:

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

The response must never contain:

- token;
- Cookie values;
- Authorization headers;
- credential query parameters;
- full raw environment variables.

Add a Tools menu item:

```text
引擎诊断
```

Open a standard WinForms dialog with:

- read-only multiline diagnostics text;
- `复制诊断信息`;
- `关闭`;
- `AccessibleName = 引擎诊断`;
- stable Tab order.

Clipboard copy uses the normalized diagnostic text only.

## 7. Local rolling logs

Create engine-local logs under:

```text
<engine-root>/.musicdl-runtime/logs
```

This avoids Windows Controlled Folder Access and stays beside other engine runtime data.

Use Python `RotatingFileHandler`:

```text
musicdl-accessible.log
maxBytes = 1048576
backupCount = 5
encoding = utf-8
```

Log records include:

- UTC timestamp;
- level;
- component;
- event;
- task/job ID when applicable;
- sanitized summary.

Events:

```text
engine.started
engine.stopped
engine.download_directory_fallback
search.job_created
search.job_cancel_requested
search.job_finished
download.task_created
download.task_finished
download.directory_fallback
settings.updated
diagnostics.requested
```

Privacy rules:

- Never log token.
- Never log Cookie values.
- Never log Authorization headers.
- Redact URL query values after sanitizing the URL path.
- Do not log raw exceptions containing user paths beyond the relevant download path.
- The diagnostics page shows the log folder path and provides `打开日志文件夹`.

## 8. Chinese source display names

Keep stable source IDs unchanged:

```text
MiguMusicClient
NeteaseMusicClient
QQMusicClient
KuwoMusicClient
QianqianMusicClient
```

Change built-in display names to:

```text
咪咕音乐
网易云音乐
QQ音乐
酷我音乐
千千音乐
```

Search-job source status adds:

```text
display_name
```

The desktop maps by `source` ID as a fallback, but normally displays `display_name`.

## 9. Completed-download file management

Queue rows add:

```text
保存路径
```

For a completed selected task, enable:

```text
打开所在文件夹
```

Behavior:

- Use the engine-verified task file path.
- Resolve the folder with `Path.GetDirectoryName`.
- Verify the resolved path is inside the configured download directory before opening Explorer.
- Do not open the audio file automatically.
- Do not expose paths from unrelated tasks.

Additional download checks:

- Before starting a download, check disk free space.
- A conservative minimum is the expected file size plus 64 MiB.
- If expected size is unknown, require at least 64 MiB.
- On failure, use `disk_space_low`.
- Long or invalid names continue to use the task-ID filename strategy.

## 10. Cookie management

Cookies are optional and source-specific.

### Storage

Desktop settings stores only DPAPI-encrypted payloads:

```text
EncryptedSourceCookies
```

The plaintext Cookie values never persist in settings and never enter logs.

Use .NET `ProtectedData` with:

```text
DataProtectionScope.CurrentUser
```

The settings file remains local to the current Windows user.

### UI

Add a Tools menu item:

```text
Cookie 设置
```

The dialog contains one masked multiline input for each cookie-capable source. Initially only:

```text
QQ音乐
```

Controls:

- `保存 Cookie`;
- `清除全部`;
- `关闭`;
- `AccessibleName = Cookie 设置`.

The dialog says that Cookies are stored only on this computer for personal use and must not be shared.

### Engine transfer

Add:

```http
PUT /runtime/source-cookies
```

Body example:

```json
{
  "cookies": {
    "QQMusicClient": "value-only"
  }
}
```

Rules:

- Requires `X-Engine-Token`.
- Cookies are stored only in engine memory.
- Engine restart clears Cookies.
- The engine never echoes values back.
- Diagnostics reports only `cookie_source_count`.

When Cookies are updated, invalidate cached source clients so subsequent searches use them.

## 11. Proxy configuration

Add a basic optional proxy setting.

### Storage

Desktop settings stores an encrypted proxy payload:

```text
EncryptedProxyConfiguration
```

Proxy values use DPAPI CurrentUser protection.

### Fields

```text
mode: none | http | socks5
host
port
username
password
```

MVP accepts:

```text
http://host:port
socks5://host:port
```

Credential support may be included, but values must never persist unencrypted or enter logs.

### Engine transfer

Add:

```http
PUT /runtime/proxy
```

Proxy configuration is stored only in engine memory.

Because existing source clients may cache sessions, saving proxy settings prompts:

```text
代理设置将在重启应用后生效。
```

No automatic engine restart is required in Phase 2.

Diagnostics exposes only:

```text
proxy_configured
```

## 12. Accessibility requirements

Every new control and dialog follows Phase 1 rules:

- concise AccessibleName;
- labels explicitly associated with inputs;
- panels and labels are not Tab stops;
- logical Tab order;
- no polling-driven focus or selection changes;
- status updates through visible text and UIA polite notification;
- standard WinForms controls only;
- errors conveyed by text, not color alone;
- disabled controls retain readable text.

New shortcuts:

```text
取消搜索: Ctrl+Shift+C
诊断: none, menu-only
Cookie 设置: none, menu-only
```

NVDA/Narrator must be able to read the progress list row by row and column by column.

## 13. Testing strategy

Engine tests:

- cancellation state transitions;
- late-result discard;
- queued/searching cancellation;
- per-source failure isolation;
- localized source names;
- diagnostics privacy;
- log redaction;
- Cookie runtime handling;
- disk-space failure;
- no regression to blocking `/search`.

Desktop tests:

- model snake_case contracts;
- API client calls;
- Presenter cancellation and polling;
- progress-list updates;
- focus preservation;
- error catalog;
- diagnostic dialog;
- download path opening;
- Cookie DPAPI round trip;
- proxy persistence;
- queue regressions.

Manual verification:

- NVDA full workflow;
- Narrator full workflow;
- keyboard-only full workflow;
- High Contrast;
- 100/125/150% DPI;
- real search cancellation;
- real download and folder opening;
- log folder and diagnostic privacy review.

## 14. Acceptance criteria

Phase 2 is complete when:

1. A stuck source can be explicitly cancelled.
2. Each selected source has readable progress and status.
3. No source failure prevents other sources from displaying.
4. Common errors produce actionable Chinese messages.
5. Diagnostics exposes runtime facts without secrets.
6. Rolling logs capture key events without credentials.
7. Built-in source names are Chinese.
8. Completed downloads expose a safe folder-opening action.
9. Cookie-capable sources accept locally encrypted Cookie input.
10. Optional proxy configuration can be saved for restart.
11. Automated suites pass.
12. Manual NVDA/Narrator/keyboard/High Contrast/DPI audits pass.
