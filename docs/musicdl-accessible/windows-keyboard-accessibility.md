# MusicDL Windows keyboard accessibility

The Windows Core MVP is keyboard-first and screen-reader-first. Actions run only when the user activates a visible button, menu item, or shortcut. Selecting or moving focus in a list never searches, downloads, refreshes, cancels, or retries.

## Portable startup

1. Start `MusicDLAccessible.exe`. NVDA or Narrator may already be running.
2. Review `启动状态`, then review `启动详细输出` with the screen reader reading commands.
3. If initialization fails, press `Tab` to `重试启动引擎` and activate it with `Enter` or `Space`.
4. After `引擎已就绪。`, the main window opens and focus enters its normal `Tab` order.

## Shortcut map

| Action | Shortcut |
|---|---|
| Focus keyword | `Ctrl+L` |
| Search | `Ctrl+Enter` |
| Add selected to queue | `Ctrl+D` |
| Refresh queue | `F5` |
| Cancel selected task | `Ctrl+Delete` |
| Retry selected task | `Ctrl+R` |
| Main menu | `Alt` or `F10` |

`Ctrl+L`, `Ctrl+Enter`, `Ctrl+D`, `F5`, `Ctrl+Delete`, and `Ctrl+R` are bound through `ToolStripMenuItem.ShortcutKeys`. The classic Windows menu keys `Alt` and `F10` remain native and are not overridden.

Shortcut availability follows the active workflow and the busy state: focus, search, and add are enabled in search view; refresh, cancel, and retry are enabled in queue view; all action shortcuts are disabled during a busy operation. This prevents a shortcut from operating a hidden control or starting concurrent work.

MenuStrip and ToolStripMenuItem are a deliberate Task 9 exception to the broader MainMenu guidance. ToolStripMenuItem.ShortcutKeys supports Ctrl+Enter directly and exposes the action shortcuts discoverably, so the implementation keeps the native MenuStrip keyboard model while preserving the required shortcut map.

## Keyboard workflow

1. Use `Alt` or `F10` to open the main menu. Use arrow keys to move, `Enter` or `Space` to activate, and `Esc` to leave the menu.
2. Use `Tab` and `Shift+Tab` through the stable workflow order:
   - `引擎地址`
   - `访问令牌`
   - `连接测试`
   - `关键词`
   - `音源`
   - `搜索`
   - `搜索结果`
   - `添加到下载队列`
   - `下载队列`
   - `取消任务`
   - `重试任务`
   - `刷新队列`
3. In the keyword field, use `Ctrl+L` to return focus to it and `Ctrl+Enter` to search.
4. In search results, use arrow keys to review rows, `Space` or checkbox interaction as supported by the focused control, and `Ctrl+D` only after explicitly selecting the songs to download.
5. Switch to queue view, use arrow keys to select a task, then use `F5`, `Ctrl+Delete`, or `Ctrl+R` for the explicit refresh, cancel, or retry action.
6. Read the `状态` label after each action. Connection success is announced visibly as `连接成功`; failures include a readable engine error or error code. Settings are saved only after the connection health check succeeds.

Layout panels, group boxes, labels, and noninteractive status text are not tab stops. Every actionable control keeps an explicit `TabIndex` in the workflow order and has a concise `AccessibleName`.

## Settings dialog keyboard workflow

1. Press `Alt+F`, arrow or review to `设置`, and activate it with `Enter` or `Space`. The menu order is `设置`, then `退出`.
2. Move to `下载目录` and enter the engine download directory. Its label and accessible name are both `下载目录`.
3. Move to `每音源结果数` and set a value from 1 through 20 with `Up Arrow`, `Down Arrow`, or typed digits. The field uses a standard `NumericUpDown` control.
4. Move to `保存设置` and activate it with `Enter` or `Space` to persist both fields. The app reports `设置已保存。下载目录将在下次启动引擎时生效。`, closes the dialog with OK, and applies the result limit to later searches.
5. Activate `取消` or press `Esc` to preserve the previously saved settings. The app reports `已取消设置。` and keeps the dialog result as Cancel.

## NVDA verification flow

Start NVDA before launching the Windows app.

1. Open the app and press `Tab`. Confirm NVDA reads the controls in the tab order above and does not stop on layout panels or labels.
2. Enter the engine base URL in `引擎地址` and the token in `访问令牌`. Confirm NVDA reads the masked token field without speaking the token value.
3. Activate `连接测试`. Confirm NVDA announces `连接成功` or a readable engine error, and that focus remains predictable.
4. Press `Ctrl+L`. Confirm NVDA announces focus on `关键词`; enter a keyword and press `Ctrl+Enter`. Confirm the status is announced without a search starting on every focus or selection change.
5. Move to `搜索结果`. Use the NVDA table navigation commands to read all columns for one result: 标题, 歌手, 专辑, 音源, 音质, and 时长.
6. Select a result and press `Ctrl+D`. Confirm the status reports the add and focus does not jump unexpectedly.
7. Switch to `下载队列` from `视图`. Review queue columns: 标题, 音源, 状态, 进度, 已下载, and 失败原因. Confirm polling updates text without stealing focus.
8. Select a queued or downloading task and press `Ctrl+Delete`; select a failed task and press `Ctrl+R`. Confirm NVDA announces the resulting status or readable error.
9. Press `Alt`, then `F10`. Confirm both open the main menu natively. Exercise arrow keys, `Enter`, and `Esc`; confirm no menu activation happens merely from navigation.
10. Stop the engine and retry an operation. Confirm the visible red status and NVDA notification expose the failure. Restart the engine and confirm retry or connection recovery is readable.
11. Press `Alt+F` and open `设置`. Confirm NVDA reads `下载目录`, `每音源结果数`, `保存设置`, and `取消`; activate Save or Cancel and confirm the matching Chinese status.

## 2026-11-10 Phase 2 keyboard update

### Phase 2 shortcut map

| Action | Activation | Notes |
|---|---|---|
| Cancel search | `Ctrl+Shift+C`, the `取消搜索` button, or `操作` → `取消搜索` | Enabled only while an active search can be cancelled. Automated activation is covered. Final physical delivery was BLOCKED on this machine: two independent `SendInput`/`keybd_event` attempts did not reach the app even though the menu item was enabled during a running search. |
| Diagnostics | `工具` → `引擎诊断` only | No shortcut. |
| Cookie settings | `工具` → `Cookie 设置` only | No shortcut. |
| Proxy settings | `工具` → `代理设置` only | No shortcut. |
| Open containing folder | Focus `打开所在文件夹`, then `Enter` or `Space` | No dedicated shortcut. Available only for a selected completed task with an available verified file. Selection alone never opens Explorer. |

`Alt`/`F10`, arrow keys, `Enter`, `Space`, and `Esc` remain the native MenuStrip navigation model. Every action remains explicit: focus movement, list selection, dialog field changes, and polling never search, cancel, download, refresh, save credentials, or open a folder.

### Phase 2 main-window workflow

1. Search view order: `引擎地址`, `访问令牌`, `连接测试`, `关键词`, `音源`, `搜索`, `取消搜索`, `音源进度`, `搜索结果`, `添加到下载队列`.
2. Queue view order: `下载队列`, `取消任务`, `重试任务`, `刷新队列`, `打开所在文件夹`. Review queue columns with arrow keys; select a completed available task before activating `打开所在文件夹`.
3. During search, review `音源进度` columns `音源`, `状态`, `结果数`, and `说明`. Activate `取消搜索` only after deciding to cancel. Expect `已请求取消搜索。`, possible `取消中：…`, then `搜索已取消：…` when all in-flight work has finished.
4. Use `视图` to switch between `搜索` and `下载队列`. Polling updates text and state without stealing focus or clearing list selection.
5. Use `工具` for `检查上游更新`, `Cookie 设置`, `代理设置`, and `引擎诊断`. These commands are disabled while the presenter is busy and have no hidden shortcut.
6. Use `帮助` → `键盘说明` to review the shortcut summary.

### Phase 2 dialog workflows

- **引擎诊断:** `引擎诊断信息` is one read-only text stop. Tab order is the text, `复制诊断信息`, `关闭`, `打开日志文件夹`. `打开日志文件夹` only opens the verified local log directory; it does not launch a log file.
- **Cookie 设置:** tab order is `QQ音乐 Cookie`, `保存 Cookie`, `清除全部`, `关闭`. The input is masked. The local-only/personal-use explanation is readable but not an action. Save/clear are the only transfer actions.
- **代理设置:** tab order is `代理类型`, `代理主机`, `代理端口`, `代理用户名`, `代理密码`, `保存代理设置`, `清除代理设置`, `关闭`. Password input is masked. `none` disables dependent fields; changing the mode or moving focus does not save or transfer anything.

### Phase 2 verification boundary

The recorded UIA/MSAA/window evidence and automated activation tests support the navigation, progress, cancellation, download, and safe folder-opening workflow above. Human keyboard-only completion and physical `Ctrl+Shift+C` confirmation remain required before accessibility certification. NVDA was only a PARTIAL PASS, while Narrator, High Contrast, and DPI checks remain BLOCKED. See `windows-phase2-usability-verification.md`.
