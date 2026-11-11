# Final branch review fix: download failure normalization

- **Date:** 2026-11-11
- **Branch:** `release/final-audit`
- **Audit base:** `ee6fe6743e18d0d46669692e5b4904b75b951101`
- **Scope:** Important findings I1 and I2 from `reviews/final-branch.md`
- **Status:** Implementation defects fixed; fresh full engine and desktop Release verification pass.

## Root cause and fix

### I1 — polling exceptions bypassed normalization

`TaskManager.poll_once()` formatted an exception from `handle.poll()` directly into `download_start_failed`, which leaked through `DownloadTask.error_message`, the `download.failed` event, API task payloads, and desktop queue rendering.

The branch now:

1. passes the exception through `redact_exception()` before logging or classification;
2. classifies the redacted technical text with the existing `normalize_failure()` catalog;
3. emits a separate `download.poll_failed` event through centrally redacted `log_event()` with the exception type/detail and stable code;
4. stores only the catalog code/action text in task and public event state.

A non-secret `ConnectError` polling failure remains classified as `network_unavailable`, receives the fixed Chinese action text, and retains technical logging.

### I2 — `file_not_available` reached the queue as English

A successful handle report rejected by `_safe_completed_path()` now resolves through `ErrorCategory.file_not_available` in the engine catalog. The exact same code/message is present in the desktop catalog, and queue rendering uses the stable code rather than trusting `ErrorMessage`.

The fixed message is:

> 下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。

The engine continues to set `file_available=false`, omit the completed path, and reject `/downloads/{task_id}/file` when the resolved file is missing. Existing path containment checks are unchanged.

## RED evidence

All RED tests were added and observed failing before production changes.

| Surface | Command / focus | RED result |
|---|---|---|
| Engine task/catalog/event/API/logging | `.venv\Scripts\python.exe -m pytest -q tests/test_download_poll_exception_privacy.py tests/test_error_catalog.py tests/test_error_catalog_wiring.py` | **4 failed, 46 passed**; failures exposed `download_start_failed`, raw poll text, missing `download.poll_failed` logging, and English `file_not_available` text |
| Desktop catalog | `dotnet test tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj -c Release --filter FullyQualifiedName~ErrorCatalogTests --no-build` | **1 failed, 15 passed**; `file_not_available` normalized to `unknown` |
| Desktop Presenter/view queue | `dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj -c Release --filter FullyQualifiedName~Queue_rendering_maps_known_failure_codes` | **1 failed, 0 passed**; queue displayed English and raw `RuntimeError` text |

## GREEN evidence

| Verification | Command / focus | Result |
|---|---|---|
| Engine focused | `.venv\Scripts\python.exe -m pytest -q tests/test_download_poll_exception_privacy.py tests/test_error_catalog.py tests/test_error_catalog_wiring.py tests/test_tasks.py` | **54 passed**, 0 failed, 1 existing FastAPI TestClient deprecation warning |
| Desktop catalog focused | `dotnet test tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj -c Release --filter FullyQualifiedName~ErrorCatalogTests` | **16 passed**, 0 failed, 0 skipped |
| Desktop Presenter/view focused | `dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj -c Release --filter FullyQualifiedName~Queue_rendering_maps_known_failure_codes` | **1 passed**, 0 failed, 0 skipped |

## Privacy and UI proof

The new engine regression injects `audit-token-secret` and `audit-cookie-secret` into a throwing `handle.poll()` and proves they are absent from:

- public `DownloadTask.error_message`;
- in-memory `download.failed` event data;
- GET task and list-task API payloads;
- the events API payload;
- the diagnostics API payload.

It also proves the raw exception phrase and `RuntimeError` do not reach those public surfaces. Logging still contains the exception type and useful detail, but the planted values are replaced by central redaction markers. The desktop Presenter/view test drives `PollTickAsync()` into `MainForm.SetTasks()` and proves neither marker, the raw exception type/detail, nor the English availability sentence is rendered in the queue failure column.

## Full verification totals

| Verification | Working directory | Result |
|---|---|---|
| Full engine suite | `musicdl-accessible/engine` → `.venv\Scripts\python.exe -m pytest -q` | **206 passed**, 0 failed, 1 pre-existing Starlette/httpx deprecation warning, in 5.67s |
| Full desktop Release build | `musicdl-accessible/desktop` → `dotnet build WindowsCore.sln -c Release` | **PASS**, 0 warnings, 0 errors |
| Full desktop Release tests | `musicdl-accessible/desktop` → `dotnet test WindowsCore.sln -c Release --no-build` | **252/252 passed** (Models 31, ApiClient 30, Presentation 191), 0 failed, 0 skipped |

Combined automated total after this fix: **458 passed, 0 failed, 0 skipped** (engine 206 plus desktop 252). This is 6 more passing automated checks than the audited base totals (202 engine plus 250 desktop). The only automated warning is the pre-existing third-party TestClient deprecation warning.

## Remaining concerns

No implementation concern remains from I1 or I2. The Phase 2 manual accessibility blockers and release-certification boundary documented in the final audit remain unchanged.
