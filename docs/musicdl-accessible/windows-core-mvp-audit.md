# MusicDL Accessible Windows Core MVP audit

**Audit status:** PENDING
**Audit date:** 2026-11-02
**Worktree:** `D:\000\codex\.worktrees\musicdl-windows-core-mvp`

> This is an automation-ready audit template only. The manual NVDA, keyboard-only, High Contrast, and DPI-scaling checks below have **not** been performed and remain **PENDING**. No manual check is claimed as passed.

## Result legend

| Value | Meaning |
|---|---|
| PASS | The tester observed every expected behavior during the recorded run. |
| FAIL | One or more expected behaviors were absent or wrong. Record the exact defect and blocker. |
| PENDING | The check has not yet been performed. This is the required initial state for all manual checks. |
| BLOCKED | The check could not be executed for a stated environmental reason. It does not count as PASS. |

## Launch prerequisites

1. Confirm NVDA is already running before the desktop app starts.
2. Prepare the local Engine MVP with at least one available music source and enough accessible, downloadable search results for at least two selected songs.
3. Choose a nonempty test keyword that returns at least two downloadable results.
4. Set a real local token in the current shell without writing it into this document:
   - PowerShell: `$env:ENGINE_TOKEN = '<enter the local token interactively>'`
5. From the repository root, launch both processes:
   - `powershell -NoProfile -ExecutionPolicy Bypass -File musicdl-accessible\desktop\run-engine-and-ui.ps1`
6. Confirm the launcher selects `musicdl-accessible\engine\.venv\Scripts\python.exe` when present and otherwise uses the available `python`.
7. Confirm the engine uses `engine.app:create_app` in factory mode at `http://127.0.0.1:8765`, the desktop solution builds in Debug, and `MusicDLAccessible.exe` starts.
8. Let the launcher clean up when the desktop app exits or Ctrl+C is used. If an orphan remains, stop only the PID printed by the launcher, then record that anomaly.

Do not paste the token into this audit or any captured output.

## NVDA-only core workflow checks

For every NVDA check, start with NVDA running, use the standard NVDA review and focus commands, and record the NVDA version and synthesis output in notes.

| ID | Check | Reproduction steps | Expected result | Result | Notes |
|---|---|---|---|---|---|
| NV-01 | Initial controls are perceivable | Start NVDA, launch the app, press `Tab` repeatedly from the first control, then use `Shift+Tab`; use NVDA review commands for every visible control. | NVDA announces `引擎地址`, `访问令牌`, `连接测试`, `关键词`, `音源`, `搜索`, and `搜索结果` in workflow order without reading unlabeled controls or non-tab-stop layout text as actionable controls. | PENDING |  |
| NV-02 | Base URL and token entry are perceivable | In `引擎地址`, enter `http://127.0.0.1:8765`; move to `访问令牌`, enter the local token, then use NVDA current-line/current-field commands. | NVDA announces each field and confirms that the token field is masked. It does not speak the token value during normal typed-echo suppression or field review. | PENDING |  |
| NV-03 | Successful connection is perceivable | Activate `连接测试` with `Enter` or `Space` while the engine is running. Listen for the result. | NVDA perceives `连接成功`; visible status shows the same success; focus stays in a predictable place. Settings are saved only after health succeeds. | PENDING |  |
| NV-04 | Search focus and activation are perceivable | Press `Ctrl+L`; listen for focus movement, type the prepared keyword, then press `Ctrl+Enter`. | NVDA announces focus on `关键词` and then the search progress and completion/error status. The search starts only on activation, not from focus movement. | PENDING |  |
| NV-05 | Search result columns are perceivable | Move focus to `搜索结果`, select a row, then use NVDA table navigation to read every cell. Read 标题, 歌手, 专辑, 音源, 音质, and 时长 for the same row. | NVDA reads every required column and a meaningful value (including an explicit empty-value presentation where applicable) for at least one result. | PENDING |  |
| NV-06 | One result can be queued | Select one search result, activate `添加到下载队列` or `Ctrl+D`, and listen to the status. | NVDA perceives the add-to-queue result; the status identifies success or a readable failure; focus does not jump unpredictably. | PENDING |  |
| NV-07 | Multiple results can be batch queued | Return to search results, select a second result in addition to the first, then activate `添加到下载队列` or `Ctrl+D`. | NVDA perceives the batch-add result and the status identifies the intended batch behavior or a readable failure. | PENDING |  |
| NV-08 | Queue identity, status, and progress are perceivable | Switch the view to `下载队列`, select a task, and use NVDA table navigation to read 标题, 音源, 状态, 进度, 已下载, and 失败原因. | NVDA reads queue identity and state; unknown progress is presented as `进度未知`, not as an empty cell; status/progress changes are perceivable. | PENDING |  |
| NV-09 | Cancel is perceivable | With a queued or downloading task selected in queue view, activate `取消任务` or `Ctrl+Delete`. | NVDA perceives the cancellation result; queue status changes to a readable canceled state or exposes a readable engine error. | PENDING |  |
| NV-10 | Retry is perceivable | Obtain or identify a failed task, select it in queue view, then activate `重试任务` or `Ctrl+R`. | NVDA perceives the retry result; the task changes to a valid retry state or exposes a readable engine error. | PENDING |  |
| NV-11 | Engine-loss failure is visible and perceivable | Repeat an explicit operation after stopping the engine process. Confirm visible status, then restart the engine and retry. | The failure is both visible with a readable engine error/code and perceivable through NVDA; recovery after restart is also perceivable. | PENDING |  |
| NV-12 | Dialog and focus closure are predictable | Open and close every available dialog and view, including the menu and queue/search transitions, using keyboard only. | `Esc` closes or leaves a menu/dialog predictably, focus returns to an identifiable control, and closing does not launch background work or lose the status context. | PENDING |  |

## Keyboard-only workflow checks

Perform these checks with the mouse/touch unavailable, not merely unused. Record any workaround separately; a workaround that depends on the mouse is FAIL.

| ID | Check | Reproduction steps | Expected result | Result | Notes |
|---|---|---|---|---|---|
| KB-01 | Full core workflow without mouse | Using only keyboard, connect, search, review results, add one result, add a second result for batch add, open queue, refresh, cancel a queued/downloading task, retry a failed task, and close the app. | The entire Windows Core MVP workflow completes without mouse interaction and with readable status after every explicit action. | PENDING |  |
| KB-02 | Menu keyboard model | Press `Alt`, close it, press `F10`, then navigate the menu with arrow keys; use `Enter` and `Space` where applicable and `Esc` to leave. | Both `Alt` and `F10` reach the main menu natively; arrows change selection, activation keys activate only the selected item, and `Esc` exits without triggering adjacent actions. | PENDING |  |
| KB-03 | Tab and reverse-tab traversal | Move through the whole app with `Tab`, then repeat with `Shift+Tab`. Compare the order against the documented workflow order. | Traversal covers actionable controls in the intended order and does not stop on layout panels, group boxes, labels, hidden controls, or the noninteractive status label. | PENDING |  |
| KB-04 | Required action shortcuts | Exercise `Ctrl+L`, `Ctrl+Enter`, `Ctrl+D`, `F5`, `Ctrl+Delete`, and `Ctrl+R` in their correct views; also try each shortcut in the other workflow view and during a busy operation. | Each shortcut performs only its intended enabled action; inappropriate shortcuts are unavailable in the other view and all action shortcuts are disabled while busy. | PENDING |  |
| KB-05 | Focus and list selection never trigger network work | Start the app and repeatedly move focus with `Tab`, arrows, `Alt`, and `Esc`; change list selection and checked sources without pressing an action control; wait through at least two poll intervals. | No search, add, cancel, retry, refresh-on-selection, or connection request starts from focus, selection, or navigation. Only an explicit action or the active queue poll occurs. | PENDING |  |
| KB-06 | Polling does not steal focus | Start a queue poll, focus a known control, and wait through several updates while using arrow/table navigation. | Poll updates do not move keyboard focus, dismiss a menu, reset selection, or interrupt a drag-free keyboard operation. | PENDING |  |
| KB-07 | Status and errors are keyboard-accessible | Trigger success, ordinary progress, cancellation, retry, and engine-loss states without a mouse; inspect status by keyboard and review commands. | Each state has visible, readable status text, and errors expose a meaningful engine message or code rather than only a generic dialog. | PENDING |  |

## High-contrast check

| ID | Check | Reproduction steps | Expected result | Result | Notes |
|---|---|---|---|---|---|
| HC-01 | Windows High Contrast remains usable | Activate Windows High Contrast before launching the app; complete connection, search, result review, queue, progress, cancel, retry, and error display by keyboard and NVDA. | Text, focus indicators, menu state, selection, buttons, list cells, and status colors remain visible and distinguishable; the app does not render invisible or clipped content in High Contrast. | PENDING |  |

## DPI scaling checks

Repeat launch, connection, search, result and queue review, action status, and error display at each setting. Sign out/in or restart the app as Windows requires, and record the display scale plus physical resolution.

| ID | Check | Reproduction steps | Expected result | Result | Notes |
|---|---|---|---|---|---|
| DPI-125 | 125% scaling remains usable | Set Windows display scaling to 125%, launch the app, exercise the full core workflow, resize the window within its minimum size, and inspect every control and list column. | Text and controls scale coherently; controls and columns remain reachable by keyboard and perceivable by NVDA; no text or action is clipped, overlapped, or unreachable. | PENDING |  |
| DPI-150 | 150% scaling remains usable | Set Windows display scaling to 150%, launch the app, exercise the full core workflow, resize the window within its minimum size, and inspect every control and list column. | Text and controls scale coherently; controls and columns remain reachable by keyboard and perceivable by NVDA; no text or action is clipped, overlapped, or unreachable. | PENDING |  |

## Windows Core MVP Definition of Done

| ID | Requirement | Evidence required | Result | Notes |
|---|---|---|---|---|
| DOD-01 | `dotnet build WindowsCore.sln -c Debug` succeeds. | Exit code `0`; build summary `已成功生成。`, `0 个警告`, `0 个错误` in the Automated verification section. | PASS |  |
| DOD-02 | `dotnet test WindowsCore.sln -c Debug` passes with zero failures. | Exit code `0`; 4 + 19 + 42 = 65 passed, 0 failed, 0 skipped in the Automated verification section. | PASS |  |
| DOD-03 | App starts with .NET Framework 4.8 WinForms. | Launch the built `MusicDLAccessible.exe` through the launcher and record a successful manual startup. | PENDING |  |
| DOD-04 | Health, sources, search, add download, queue, cancel, retry, and polling work against Engine MVP. | Execute the complete manual core workflow and record every result above. | PENDING |  |
| DOD-05 | No network work is triggered by focus movement, list selection, or polling. | Record KB-05 and KB-06. | PENDING |  |
| DOD-06 | Token is masked and not logged. | Confirm token masking during entry/review and inspect visible output plus app/log output without finding the token. | PENDING |  |
| DOD-07 | NVDA can complete the entire core workflow. | All NV-01 through NV-12 are PASS with no open blocker. | PENDING |  |
| DOD-08 | Keyboard-only workflow passes without mouse. | All KB-01 through KB-07 are PASS with no open blocker. | PENDING |  |
| DOD-09 | High Contrast and DPI scaling checks pass. | HC-01, DPI-125, and DPI-150 are PASS. | PENDING |  |
| DOD-10 | Manual NVDA audit is recorded with no open blockers. | Every manual row has PASS (or an explicitly fixed and retested FAIL) and no unresolved blocker. | PENDING |  |

## Automated verification

The commands below are the automation-ready checks. Manual audit completion is still required after they run.

| Command | Working directory | Exit code | Exact result | Status |
|---|---|---:|---|---|
| `dotnet build WindowsCore.sln -c Debug` | `musicdl-accessible/desktop` | 0 | `已成功生成。` / `0 个警告` / `0 个错误` / `已用时间 00:00:00.60` | PASS |
| `dotnet test WindowsCore.sln -c Debug` | `musicdl-accessible/desktop` | 0 | VSTest 17.11.1 (x64). `Desktop.Models.Tests.dll`: `已通过! - 失败: 0，通过: 4，已跳过: 0，总计: 4，持续时间: 38 ms`; `Desktop.ApiClient.Tests.dll`: `已通过! - 失败: 0，通过: 19，已跳过: 0，总计: 19，持续时间: 64 ms`; `Desktop.Presentation.Tests.dll`: `已通过! - 失败: 0，通过: 42，已跳过: 0，总计: 42，持续时间: 2 s` | PASS |
| `dotnet test WindowsCore.sln -c Debug --no-build` | `musicdl-accessible/desktop` | 0 | VSTest 17.11.1 (x64). `Desktop.Models.Tests.dll`: `已通过! - 失败: 0，通过: 4，已跳过: 0，总计: 4，持续时间: 34 ms`; `Desktop.ApiClient.Tests.dll`: `已通过! - 失败: 0，通过: 19，已跳过: 0，总计: 19，持续时间: 63 ms`; `Desktop.Presentation.Tests.dll`: `已通过! - 失败: 0，通过: 42，已跳过: 0，总计: 42，持续时间: 2 s` | PASS |

## Blockers

| ID | Related checks | Description | Owner | Status |
|---|---|---|---|---|
| None yet | — | No blocker has been created because manual checks have not yet run. | — | PENDING |

## Release sign-off

| Role | Name / reviewer | Date | Decision | Signature or evidence |
|---|---|---|---|---|
| Windows accessibility tester | PENDING | PENDING | PENDING | PENDING |
| Product/release reviewer | PENDING | PENDING | PENDING | PENDING |

**Release readiness:** PENDING. Do not treat Windows Core MVP as complete until every manual check is PASS, every blocker is closed, and the automated commands remain green.
