# Task 4 Report: Engine Diagnostics and Desktop Diagnostics Dialog

Date: 2026-11-08
Branch: `release/final-audit`
Base commit: `511af703209e5c1c6e24c1b1c6221178ac7758e1`

## Status

Implemented, preserved from the inherited partial work, and automatically verified. The authenticated engine endpoint exposes the exact 18-field snake_case diagnostics contract, and the desktop exposes an accessible, read-only diagnostics dialog with an explicit copy action.

## Inherited RED Evidence

The resumed workspace already contained `engine/engine/diagnostics.py`, `engine/tests/test_diagnostics_api.py`, and an `app.py` modification that did not register the route.

From `musicdl-accessible/engine`, the required command:

```text
D:\000\codex\musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q
```

produced:

```text
6 failed, 139 passed, 1 warning in 5.14s
```

All six failures came from the missing `GET /diagnostics` route:

- Missing token: expected HTTP 401, received HTTP 404.
- Authenticated contract request: expected HTTP 200, received HTTP 404.
- Four remaining tests received 404 or attempted to read missing keys from the FastAPI 404 payload.

The warning was the repository's existing FastAPI/TestClient `StarletteDeprecationWarning`.

## TDD Evidence

### Engine

- Added direct tests for `DiagnosticsInfo`, `build_diagnostics`, uptime semantics, source/cookie counts, and writability probes.
- The focused direct suite exposed one test-authoring error (`missing.iterdir()` against a nonexistent directory); it was corrected to `missing.exists()` before production changes.
- Wired `GET /diagnostics` through `Depends(authorized)`, using a `time.monotonic()` timestamp captured when `create_app` starts. This avoids mixing wall-clock and monotonic clocks and keeps `build_diagnostics` testable through injected times.
- Focused API result after wiring: **6 passed, 1 warning**.
- Focused direct result: **4 passed, 1 warning**.

### Desktop

Initial focused RED runs failed for the missing requested surfaces:

- `DiagnosticsModelTests`: `CS0246` for `DiagnosticsInfo`.
- `GetDiagnosticsAsync_ReturnsAuthenticatedSnakeCasePayload`: `CS0246` for `DiagnosticsInfo` and `CS1061` because `EngineClient` lacked `GetDiagnosticsAsync`.
- Presentation flow: `CS0246` for the model and `CS1061` for the missing presenter/form test hooks.
- The first non-visible form execution failed **2/6**: WinForms `Button.PerformClick` did not invoke handlers for the unshown dialog. The tests were changed to call the tested copy/close paths directly while retaining assertions on the standard visible buttons and event wiring.

Focused GREEN:

- `DiagnosticsModelTests`: **2/2 passed**.
- `GetDiagnosticsAsync_ReturnsAuthenticatedSnakeCasePayload`: **1/1 passed**.
- Combined dialog/presenter/main-form filter `DiagnosticsFormTests|LoadDiagnostics|Diagnostics_unknown_failure|Tools_menu_opens_diagnostics`: **6/6 passed**.

## Implementation Notes

### Engine

- `DiagnosticsInfo` declares exactly:
  - `engine_version`
  - `api_version`
  - `musicdl_version`
  - `python_version`
  - `python_executable`
  - `platform`
  - `engine_pid`
  - `engine_uptime_seconds`
  - `engine_root`
  - `download_directory`
  - `download_directory_writable`
  - `search_work_directory`
  - `search_work_directory_writable`
  - `upstream_project`
  - `upstream_locked_version`
  - `source_count`
  - `cookie_source_count`
  - `proxy_configured`
- `create_app` captures its monotonic start time, passes the engine root/download/search-work paths, source metadata, installed `musicdl` version, and locked upstream metadata to `build_diagnostics`.
- Uptime is `max(0, floor(monotonic_now - monotonic_start))`; direct tests cover fractional truncation and backwards-clock clamping.
- Writability probes require an existing directory, create one uniquely named `musicdl-diagnostic-*.tmp` file with exclusive creation, and delete it. Missing/invalid targets return `false`; probe exceptions are not returned.
- Source count and cookie-source count are derived only from source metadata. No Cookie values are stored or returned.
- `proxy_configured` remains `false` until the planned Task 8 runtime state exists.

### Desktop

- `DiagnosticsInfo` uses explicit snake-case JSON properties and provides normalized, platform-newline diagnostic text for every safe field.
- `IEngineClient`/`EngineClient` add authenticated `GetDiagnosticsAsync(CancellationToken)` using the existing shared GET/token/redaction infrastructure.
- `MainPresenter.LoadDiagnosticsAsync` uses the existing busy guard, calls the client, displays the result, and routes all failures through Task 3's `DescribeError`. Unknown failures contain exception type only and never open the dialog.
- `MainForm` adds an explicit Tools menu item, `引擎诊断`, with no shortcut. It is disabled while the presenter is busy and does not request search cancellation.
- `DiagnosticsForm` is a standard WinForms modal dialog with:
  - Form and menu accessible name `引擎诊断`.
  - Associated label and read-only multiline text named `引擎诊断信息`.
  - `复制诊断信息` and `关闭` buttons.
  - Explicit stable tab order 0–3.
  - Non-tab-stop table/flow panels and display-only labels.
  - Normalized diagnostic text for display and clipboard copy.
  - Visible and UIA-announced copy status, with a safe fixed fallback message if clipboard access fails.

## Accessibility Review

- The only new main-window action is menu-only and has no custom shortcut, preserving `Alt`/`F10` and existing keyboard shortcuts including `Ctrl+Shift+C`.
- Fetching diagnostics requires an explicit menu action; no focus, selection, timer, or polling event starts it.
- The menu and both Tools actions have concise semantic accessible names.
- Dialog controls use standard WinForms controls and stable tab order: label (non-tab-stop), read-only text, copy, close.
- Table/flow containers and all display-only labels have `TabStop = false`.
- The read-only text supports standard keyboard review/copy behavior; the explicit button also copies the same normalized text.
- Copy success/failure is exposed by text and UIA notification, not color alone.
- The dialog is resizable, uses the system message font and DPI scaling, and has `关闭` as the cancel button.
- Automated structural and behavior checks pass. NVDA/Narrator, High Contrast, and multi-DPI audits remain scheduled for Task 9, as planned.

## Privacy Review

- The API response model is closed to the exact safe diagnostics fields and does not expose raw environment variables.
- Tests plant engine tokens, proxy credentials, raw environment secrets, Authorization headers, and Cookie values; none appear in the response.
- Source Cookies are represented only by `cookie_source_count`.
- Proxy credentials are represented only by `proxy_configured`.
- Probe failures report only `false`; no raw exceptions cross the API.
- Desktop unknown failures use the Task 3 catalog and expose only exception type; planted Cookie/password text is absent.
- Diagnostic display and clipboard text contain only normalized safe fields and paths required by the plan.
- No logging, Cookie storage, proxy storage, or credential persistence was added.

## Full GREEN Evidence

From `musicdl-accessible/engine`:

```text
D:\000\codex\musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q
149 passed, 1 warning in 5.09s
```

The warning is the existing FastAPI/TestClient `StarletteDeprecationWarning`.

From `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln
0 warnings, 0 errors
```

```text
dotnet test WindowsCore.sln --no-build
Desktop.Models.Tests: 30/30 passed
Desktop.ApiClient.Tests: 25/25 passed
Desktop.Presentation.Tests: 131/131 passed
Desktop total: 186/186 passed; 0 failed; 0 skipped
```

The solution and all six csproj files were inspected; the solution already includes the three source and three test projects. All projects remain .NET Framework 4.8/C# 7.3 and standard WinForms.

## Files Changed

Production:

- `musicdl-accessible/engine/engine/diagnostics.py` (new/inherited partial)
- `musicdl-accessible/engine/engine/app.py`
- `musicdl-accessible/desktop/src/Desktop.Models/DiagnosticsModels.cs` (new)
- `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Presentation/IMainView.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Forms/DiagnosticsForm.cs` (new)

Tests:

- `musicdl-accessible/engine/tests/test_diagnostics_api.py` (new/inherited partial)
- `musicdl-accessible/engine/tests/test_diagnostics.py` (new)
- `musicdl-accessible/desktop/tests/Desktop.Models.Tests/DiagnosticsModelTests.cs` (new)
- `musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/DiagnosticsFormTests.cs` (new)
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeEngineClient.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeMainView.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainFormTests.cs`

Artifacts:

- `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task4.patch`
- `docs/superpowers/reports/2026-11-07-phase2-usability/reports/task4.md`

## Patch and Self-Review

- `git diff --check` passes for the engine/desktop source and test changes. The generated patch artifact itself yields expected advisory context-line whitespace markers when checked as a text file, consistent with earlier task artifacts; `git apply --stat` parses it successfully.
- Cumulative Task 4 patch was generated against Task 3 commit `511af70` with:

```text
git diff --binary 511af70 --output=docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task4.patch -- musicdl-accessible/engine musicdl-accessible/desktop
```

- `git apply --stat` parses the patch successfully: **18 files changed, 1,135 insertions(+), 7 deletions(-)**.
- Task 2 cancellation generations, timer sequence guards, and stale-result behavior were not altered; the full 131-test presentation suite remains green.
- Task 3's error catalog/type-only unknown handling remains in use and has explicit diagnostics failure coverage.
- No unrelated ledger/review files are included in the Task 4 commit.
- No public redistribution artifact was created.

## Concerns

- `proxy_configured` is intentionally fixed to `false` until Task 8 introduces runtime proxy state.
- Manual screen-reader, High Contrast, and DPI checks remain deferred to the planned Phase 2 final accessibility audit.
