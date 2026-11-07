# Task 2 Report: Desktop Search Cancellation and Source Progress

Date: 2026-11-07
Branch: `release/final-audit`

## Status

Implemented and automated-verified. Desktop search jobs can be cancelled only by an explicit button or menu command, and search progress is displayed in a readable per-source WinForms ListView.

## TDD Evidence

### RED

- **Models:** `dotnet test musicdl-accessible/desktop/tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj --no-restore`
  - Failed before implementation with `CS0117`/`CS1061` because `CancelRequested` and `DisplayName` were absent.
- **API client:** `dotnet test musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/Desktop.ApiClient.Tests.csproj --no-restore`
  - Failed before implementation with `CS1061` because `EngineClient.CancelSearchJobAsync` was absent.
- **Presentation/UI:** `dotnet test musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj`
  - The first no-restore attempt failed with `NETSDK1047` because stale RID assets required restore; after restore, the accepted RED failure was `CS0246` because `SourceProgressItem` and the view/presenter contracts were absent.
- Initial GREEN attempts exposed four focused failures: incomplete new test setup, two legacy Tab-order expectations, and a focus-event counter that included an intentional test focus call. Root causes were corrected, and the focused suite passed.
- Independent-review regression RED: adding the stale-response and terminal-response tests failed 2/120. The stale poll replaced the final message with `正在搜索：0/2 个音源完成，已找到 1 条结果。`, and the timer remained enabled after a terminal cancellation POST.
- Final-audit regression RED: the supplied late-cancel failure test used a non-generic `Task` declaration and first failed compilation because awaiting it produced `void`; after correcting that harness declaration to `Task<bool>` without changing production code, the focused test failed 1/1 because the terminal cancellation's empty `ErrorText` had been replaced by `连接失败：引擎未响应。` when the outstanding cancellation POST failed.

### GREEN

- Focused regression: `dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj --no-restore --filter=FullyQualifiedName~Late_cancel_failure_after_terminal_cancel_does_not_replace_final_state` from `musicdl-accessible/desktop`
  - Passed after guarding stale cancellation exceptions: 1/1 (0 failures).
- Focused Presentation: `dotnet test musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj --no-restore`
  - Passed after the final-audit correction: 121/121 (0 failures).
- Full build: `dotnet build WindowsCore.sln` from `musicdl-accessible/desktop`
  - Passed with 0 warnings and 0 errors.
- Full tests: `dotnet test WindowsCore.sln --no-build` from `musicdl-accessible/desktop`
  - Desktop.Models.Tests: 13/13 passed.
  - Desktop.ApiClient.Tests: 24/24 passed.
  - Desktop.Presentation.Tests: 121/121 passed.
  - Total: 158/158 passed.

## Files Changed

Production:

- `musicdl-accessible/desktop/src/Desktop.Models/SearchModels.cs`
- `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Presentation/IMainView.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs`

Tests/support:

- `musicdl-accessible/desktop/tests/Desktop.Models.Tests/EngineModelTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeEngineClient.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeMainView.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainFormTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/KeyboardWorkflowTests.cs`

Artifacts:

- `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task2.patch`
- `docs/superpowers/reports/2026-11-07-phase2-usability/reports/task2.md`

## Behavior Review

- Search-job models deserialize and serialize `cancel_requested` and source `display_name` using snake_case JSON keys.
- `EngineClient.CancelSearchJobAsync` posts to the authenticated, escaped `search-jobs/{id}/cancel` route and accepts the expected HTTP 202 response.
- Presenter tracks the active job, prevents duplicate cancel requests, reports `已请求取消搜索。`, and reserves the exact final wording `搜索已取消：{completed}/{total} 个音源完成，已找到 {result_count} 条结果。`.
- Polling remains explicit/incremental and never invokes cancellation. Cancel actions originate only from the button or `Ctrl+Shift+C` menu command.
- Running sources are shown as `取消中` while cancellation is pending; queued, completed, failed, and cancelled sources use the planned Chinese states.
- Source display names prefer engine-localized names, then configured source names, then stable source IDs.
- Search result appending and queue selection behavior remain covered by regression tests.
- Each search job has a generation. Poll and cancel outcomes captured before a terminal transition—including cancellation request exceptions—are discarded after that transition, so a stale running poll or failed late cancellation cannot append results, replace source progress, or overwrite the exact cancelled status.
- A terminal cancellation POST stops the search timer immediately without waiting for another tick.

## Accessibility Review

- Added a standard details-mode `ListView` named `音源进度` with columns `音源`, `状态`, `结果数`, and `说明`.
- The progress list is one Tab stop between source/search actions and search results; labels and container panels remain non-tab stops.
- `取消搜索` button and `操作(&O)` menu action have concise accessible text and `Ctrl+Shift+C`.
- Cancel controls are disabled when inactive or after cancellation is requested, and disabled text remains readable.
- Progress refresh preserves the progress-list selection, search-result selection, queue selection, and keyboard focus. Tests also assert no focus events are generated by the update.
- Status changes use the established visible status label. The existing UIA notification code remains wired through `SetStatus`, but cancellation-specific UIA announcement is not separately asserted; general polling notifications are covered by existing tests.
- Cancellation is never triggered by focus, selection, hover, timer, or background event; only an explicit control/menu action starts it.

## Self-Review

- No engine files were modified.
- UI-facing JSON contract tests use snake_case.
- Job IDs are escaped in client tests with slash, question mark, equals, and space characters.
- Tested transport failures map to Chinese text, engine API failures expose their stable code and engine-provided message, and unhandled desktop exception types are not rendered as raw exception text.
- `git diff --check -- musicdl-accessible/desktop` passed with no whitespace errors; the generated patch artifact intentionally retains unified-diff context blank markers.
- Full solution build and all 158 desktop tests passed after the final-audit correction.

## Concerns

- NVDA/Narrator, keyboard-only manual passes, High Contrast, 100/125/150% DPI, and real multi-source cancellation remain scheduled for the Phase 2 final accessibility/release audit (Task 9).
- No engine integration mismatch was found; this task consumed the Task 1 cancellation endpoint without changing it.
