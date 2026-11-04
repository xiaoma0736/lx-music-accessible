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
