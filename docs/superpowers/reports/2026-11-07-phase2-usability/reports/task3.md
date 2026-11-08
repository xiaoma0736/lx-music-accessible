# Task 3 Report: Stable Error Catalog

Date: 2026-11-08
Branch: `release/final-audit`

## Status

Implemented, independently reviewed, corrected, and automated-verified. Engine and desktop failures use stable codes and fixed actionable Chinese text; upstream-check failures and non-catalog API failures no longer expose raw technical text or credentials.

## TDD Evidence

### Initial RED

- **Python catalog and wiring:** from `musicdl-accessible/engine`, ran `./.venv/Scripts/python.exe -m pytest -q tests/test_error_catalog.py tests/test_error_catalog_wiring.py`.
  - Initial result: **2 collection errors**, both caused by `ModuleNotFoundError: No module named 'engine.error_catalog'`; 1 pre-existing Starlette deprecation warning.
- **Desktop model:** from `musicdl-accessible/desktop`, ran `dotnet test tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj --no-restore`.
  - Initial result: compilation failed with `CS0246` for `ActionableError` and `CS0103` for `ErrorCatalog`.
- **Presenter:** the corrected focused filter initially failed **3/4** because known and unknown exceptions still exposed raw text; source progress already displayed the engine-provided message.
- **Stable-code supplement:** `pytest -q tests/test_error_catalog_wiring.py -k "stable"` initially failed **2/2** when a stable adapter code was not honored.

### Independent-review RED

- **Catalog/upstream privacy and classification:** `./.venv/Scripts/python.exe -m pytest -q tests/test_error_catalog.py tests/test_upstream_api.py`
  - Review result before fixes: **8 failed / 33 passed**.
  - Failures proved: HTTP 404/418/400 became `unknown`; unrelated `KeyError`/`AttributeError` and generic filename/illegal-character wording overclassified; upstream errors returned the original non-semver tag; and a proxy URL, password, Authorization value, and bearer token reached the API response.
- **Desktop bypass:** `dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj --no-restore --filter FullyQualifiedName~Non_catalog_api_failure`
  - Review result before fix: **1 failed / 0 passed**. `search_failed` bypassed the catalog and exposed an HTML body containing a password.
- **Final overclassification supplement:** `pytest -q tests/test_error_catalog.py -k false_positives`
  - Failed **1/9** for `query contains an illegal character` being classified as `file_name_invalid`.

### Final re-review RED

- `./.venv/Scripts/python.exe -m pytest -q tests/test_error_catalog.py -k "HTTPError or false_positives"`
  - Before the final fix: **3 failed / 13 passed**. Statusless `HTTPError: request failed`, ambiguous `HTTPError: 403`, and the ambiguous cookie-wording false positive all normalized to `unknown`.
- The implementation branch had special-cased 403/statusless HTTPError as unknown. This conflicted with the plan's generic HTTPError classification.

### GREEN

- Focused catalog after all review fixes: `./.venv/Scripts/python.exe -m pytest -q tests/test_error_catalog.py`
  - **40 passed, 1 warning**.
- Focused upstream API: `./.venv/Scripts/python.exe -m pytest -q tests/test_upstream_api.py`
  - **4 passed, 1 warning**.
- Full Python suite from `musicdl-accessible/engine`: `./.venv/Scripts/python.exe -m pytest -q`
  - **139 passed, 1 warning**.
  - Warning: repository's existing FastAPI/TestClient `StarletteDeprecationWarning`.
- Full desktop build from `musicdl-accessible/desktop`: `dotnet build WindowsCore.sln`
  - **0 warnings, 0 errors**.
- Full desktop tests from `musicdl-accessible/desktop`: `dotnet test WindowsCore.sln --no-build`
  - Desktop.Models.Tests: **28/28 passed**.
  - Desktop.ApiClient.Tests: **24/24 passed**.
  - Desktop.Presentation.Tests: **125/125 passed**.
  - .NET total: **177/177 passed**.

## Files Changed

Production:

- `musicdl-accessible/engine/engine/error_catalog.py` (new)
- `musicdl-accessible/engine/engine/app.py`
- `musicdl-accessible/engine/engine/musicdl_adapter.py`
- `musicdl-accessible/engine/engine/search_jobs.py`
- `musicdl-accessible/engine/engine/tasks.py`
- `musicdl-accessible/desktop/src/Desktop.Models/ErrorCatalog.cs` (new)
- `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`

Tests:

- `musicdl-accessible/engine/tests/test_error_catalog.py` (new)
- `musicdl-accessible/engine/tests/test_error_catalog_wiring.py` (new)
- `musicdl-accessible/engine/tests/test_upstream_api.py`
- `musicdl-accessible/engine/tests/test_download_failure_messages.py`
- `musicdl-accessible/engine/tests/test_musicdl_adapter.py`
- `musicdl-accessible/engine/tests/test_search_job_api.py`
- `musicdl-accessible/engine/tests/test_search_job_manager.py`
- `musicdl-accessible/desktop/tests/Desktop.Models.Tests/ErrorCatalogTests.cs` (new)
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainFormTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/KeyboardWorkflowTests.cs`

Artifacts:

- `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task3.patch`
- `docs/superpowers/reports/2026-11-07-phase2-usability/reports/task3.md`

## Behavior Review

- `ErrorCategory` exposes exactly the ten requested stable values.
- `normalize_failure(message)` returns `(stable_code, fixed_Chinese_action_text)` and never interpolates the original exception, URL, cookie, credential, or stack text.
- Detection covers network/source unavailability, denied download directories, engine readiness, explicit source-cookie requirements, no results, low disk space, invalid filenames, upstream response changes, and unknown failures.
- Generic HTTP errors classify as `source_unavailable`, including statusless requests, 400, 404, 418, 403, and 5xx responses. Specialized permission, disk-space, and clearly required cookie checks run first.
- Unrelated `KeyError`/`AttributeError`, generic filename wording, and illegal characters outside a filename no longer overclassify. Clear response-format/selector changes still classify as `upstream_changed`.
- Blocking search and search jobs normalize each source independently; successful and no-result sources complete without adding a failure. Stable `source_no_results` codes also complete with an empty result list.
- Download start, poll, and child-process failure text is normalized into task state and events without raw technical details.
- `GET /upstream/check` preserves project, current version, latest version, update flag, and release URL fields but returns fixed Chinese failure text. It never returns the caught exception, raw response body, proxy URL, password, Authorization value, or bearer token.
- Desktop `ActionableError`/`ErrorCatalog` maps every stable code to the same Chinese action text. All Presenter API failures now pass through this catalog; non-catalog API codes receive the generic safe unknown action rather than raw code/body/message text.
- Unknown non-API exceptions expose only the exception type and action guidance. Transport failures map to `network_unavailable`.
- Source progress uses engine-provided actionable text. Task 2 cancellation generation/stale-response protections remain green.

## Compatibility and Privacy Review

- Runtime: Python 3.13.12; desktop remains C# 7.3/net48 and builds with SDK 9.0.310.
- Existing API JSON fields remain snake_case; `ActionableError` serializes `code` and `message`.
- No logging facility was added and no technical detail was logged. Original details are intentionally discarded pending Task 5's separate redacted rolling-log implementation.
- Regression tests cover upstream proxy credentials, HTML bodies, cookies, passwords, Authorization values, stack markers, URLs with credentials, and raw exception class text.
- A production search for raw upstream/exception/credential markers found no remaining match in engine and Presenter production paths.
- `engine/engine/errors.py` remains unchanged because existing API errors already use stable codes and fixed engine-controlled messages; Task 3 normalization flows through search response dictionaries, upstream-check fields, and download task state.

## Self-Review

- `git diff --check` passed for the task changes.
- Combined cumulative engine/desktop patch was regenerated against the pre-Task 3 commit (`cfacc9e`) with `git diff --binary cfacc9e --output=... -- musicdl-accessible/engine musicdl-accessible/desktop`.
- `git apply --stat` parsed the regenerated patch successfully.
- No Task 5 diagnostics/logging, Cookie settings, proxy settings, or download file-management behavior was implemented here.
- No public redistribution artifact was created.

## Concerns

- Message-only classification is intentionally conservative; rare upstream failures can become `unknown`. Task 5 diagnostics/redacted logs should preserve those technical details for diagnosis.
- Manual NVDA/Narrator, High Contrast, and DPI audits remain scheduled for the Phase 2 final accessibility audit. This task changes visible error text only and does not add a focusable control.
