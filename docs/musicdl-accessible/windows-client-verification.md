# Windows 客户端验证记录

日期：2026-11-05
证据修订：`hotfix/search-latency`
热修复范围：并发搜索已选音源、桌面引擎搜索 5 分钟超时，以及可见且可读屏的长时搜索状态。

## 自动化验证

- 引擎 pytest：通过 - Python 3.13.12 下 69 个测试通过（在 `musicdl-accessible\engine` 中运行 `musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest -q`，退出码 0）。
- 桌面构建：通过 - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` 完成，0 个警告和 0 个错误，退出码 0。
- 桌面测试：通过 - 4 + 21 + 80 = 105 个测试通过，运行 `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`，退出码 0。
- 仓库检查：通过 - `git diff --check` 退出码 0。

### 搜索延迟修正

引擎此前按顺序搜索每个已选音源。桌面 HttpClient 也使用默认 100 秒超时，因此真实多音源搜索可能在引擎仍继续工作时返回 `连接失败：引擎未响应。`。

真实适配器现在并发搜索已选音源，保持每个音源的失败隔离，并使用锁保护缓存客户端创建。桌面搜索超时为 5 分钟。搜索活动期间，状态显示为 `正在搜索，最多可能需要约 5 分钟。`。

### 搜索冒烟证据

重建后的可执行文件被直接启动，经过身份验证的 `/health` 返回 `status=ok`，`musicdl_version=2.14.0`。

搜索关键词：`周杰伦`
每个音源结果数：5

- 实际耗时：200.3 秒。
- 咪咕：5 条结果。
- 网易云：5 条结果。
- QQ：5 条结果。
- 酷我：0 条结果。
- 千千：0 条结果。
- 音源失败：0。
- 主窗口切换：观察到窗口标题为 `MusicDLAccessible`。

本次运行没有执行或声称下载、取消、重试、NVDA、Narrator 或读屏器通过。

## 2026-11-06 搜索任务流式验证

证据修订：`feature/search-job-streaming`

### 自动化验证

- 引擎 pytest：通过 - Python 3.13.12 下 82 个测试在 6.64 秒内通过（从 `musicdl-accessible\engine` 运行 `.venv\Scripts\python.exe -m pytest`，退出码 0）。
- 桌面构建：通过 - `dotnet build musicdl-accessible\desktop\WindowsCore.sln -c Debug` 完成，0 个警告和 0 个错误，退出码 0。
- 桌面测试：通过 - 12 + 23 + 100 = 135 个测试通过，运行 `dotnet test musicdl-accessible\desktop\WindowsCore.sln -c Debug --no-build`，退出码 0。
- 完整验证前的焦点 Presentation 套件：通过 - 100/100 个测试通过。
- `git diff --check`：退出码 0。

### 流式 GUI 冒烟

重建前先关闭可执行文件，然后从 Debug 构建启动。PID 为：

- 应用：`MusicDLAccessible.exe`，PID 22356。
- 拥有的引擎进程树：venv Python PID 23728 及其基础 Python PID 24988，运行 `-m uvicorn engine.app:create_app --factory --host 127.0.0.1 --port 8765`。
- 经过身份验证的 `GET /health`：通过；响应 `status=ok`，`musicdl_version=2.14.0`。

搜索关键词：`周杰伦`；启用音源：5；每个音源结果数：10；未触发下载。

关键词通过 `WM_SETTEXT` 输入到真实应用，搜索通过真实 Search 按钮上的 `BM_CLICK` 激活。WinForms 编辑框/按钮的托管 UIA 模式不可用，因此冒烟测试使用原生 Win32 控件消息，并用 UIA 观察状态和焦点。这仍是真实 GUI 激活，没有直接调用搜索 API。

任务仍在运行时观察到的 UI 状态：

| 已用时间 | 状态 | ListView 行数 | 键盘焦点 |
|---:|---|---:|---|
| 0.07 秒 | `正在搜索：0/5 个音源完成，已找到 0 条结果。` | 0 | URL 控件，运行时 ID `42:46926938` |
| 14.03 秒 | `正在搜索：1/5 个音源完成，已找到 10 条结果。` | 此处未采样原生列表 | URL 控件，运行时 ID `42:46926938` |
| 14.95 秒 | `正在搜索：2/5 个音源完成，已找到 10 条结果。` | 此处未采样原生列表 | URL 控件，运行时 ID `42:46926938` |
| 16.22 秒 | `正在搜索：3/5 个音源完成，已找到 20 条结果。` | 此处未采样原生列表 | URL 控件，运行时 ID `42:46926938` |
| 19.01 秒 | `正在搜索：4/5 个音源完成，已找到 30 条结果。` | 第五个音源运行期间通过 `LVM_GETITEMCOUNT` 得到 30 | URL 控件，运行时 ID `42:46926938` |
| 121.01 秒 | `搜索完成：5/5 个音源完成，找到 40 条结果。` | 通过 `LVM_GETITEMCOUNT` 得到 40 | URL 控件，运行时 ID `42:46926938` |

增量显示：通过。结果数在进入完成状态前增加，并且第五个音源仍在运行时 `LVM_GETITEMCOUNT` 报告 30。焦点：通过 - UIA 在包括完成在内的每个采样点都报告同一个焦点 URL 控件；轮询没有移动焦点。选择：通过 - 没有行被选中，选择在整个完成过程中保持为空；自动化 WinForms 测试额外覆盖了追加结果时保持已选 `SongId`。托管 UIA 树只暴露 ListView 表头，不暴露行元素，因此行数使用原生 ListView 条目计数消息验证。

GUI 搜索后，使用相同关键词、音源和结果数配置，通过经过身份验证的流式 API 获得了额外的每音源证据。已知任务 ID `5293566015a44f4587d2540eebd134a5` 在约 74 秒内完成：

- 咪咕：10 条结果，完成，无失败。
- 网易云：10 条结果，完成，无失败。
- QQ：10 条结果，完成，无失败。
- 酷我：10 条结果，完成，无失败。
- 千千：0 条结果，完成，无失败。
- 合计：40 条结果。音源失败：0。

清理：通过 - `MusicDLAccessible.exe` PID 22356 被正常关闭。清理后不再有 MusicDLAccessible 或 musicdl 引擎/Uvicorn/Python 进程。

本次运行没有亲自观察到 NVDA、Narrator、纯键盘、高对比度或 DPI 无障碍通过。

### 2026-11-06 复审焦点修正

完成/失败轮询路径现在使用 `CompleteOperationWithoutFocus`，而不是直接设置 `IsBusy = false`。窗体会清除忙碌状态和菜单，但显式抑制恢复搜索开始前保存的控件。普通操作继续使用正常忙碌完成，并且可以恢复焦点。

重建后的可执行文件直接启动为 PID 25376。其拥有的引擎进程树包含 Python PID 12904 和 23532。搜索前先确认经过身份验证的健康检查就绪。

修正后的自动化验证：引擎 82 通过；桌面构建 0 警告/错误；桌面测试 138 通过（12 + 23 + 103）。

在应用中激活了真实 `周杰伦` 搜索。任务运行期间，焦点从 URL 控件（句柄 `46402468`）移动到 Token 控件（句柄 `790596`）。完成轮询后，焦点仍在同一个 Token 控件上；完成后 UIA 观察到进程 25376、句柄 `790596`。两秒后，状态/列表/焦点保持不变。

观察到的流式时间线：

| 已用时间 | 状态 | ListView 行数 |
|---:|---|---:|
| 12.45 秒 | `正在搜索：1/5 个音源完成，已找到 0 条结果。` | 0 |
| 13.23 秒 | `正在搜索：2/5 个音源完成，已找到 10 条结果。` | 10 |
| 16.37 秒 | `正在搜索：3/5 个音源完成，已找到 20 条结果。` | 20 |
| 40.39 秒 | `正在搜索：4/5 个音源完成，已找到 30 条结果。` | 30 |
| 89.43 秒 | `搜索完成：5/5 个音源完成，找到 40 条结果。` | 40 |

增量结果显示、最终结果数和计时器停止行为均通过；焦点自动化测试断言完成轮询后 `SearchTimerForTests.Enabled` 为 false。未请求下载。应用 PID 25376 被正常关闭，之后没有 MusicDLAccessible 或 musicdl 引擎/Uvicorn/Python 进程残留。

## 2026-11-06 终审搜索流式修复

证据修订：`feature/search-job-streaming` 终审修复（提交前 HEAD：`7f83624`）。

### 自动化验证

- 焦点引擎管理器测试：通过 - 9/9 通过（`& .venv\Scripts\python.exe -m pytest -q tests\test_search_job_manager.py`，退出码 0）。
- 焦点 Presentation/MainForm 测试：通过 - 71/71 通过（`dotnet test Desktop.Presentation.Tests.csproj -c Debug --filter "FullyQualifiedName~MainPresenterTests|FullyQualifiedName~MainFormTests"`，退出码 0）。
- 完整引擎套件：通过 - 83 通过，1 个既有 FastAPI TestClient deprecation warning（从 `musicdl-accessible\engine` 运行 `& .venv\Scripts\python.exe -m pytest -q`，退出码 0）。
- 桌面构建：通过 - 0 个警告，0 个错误（`dotnet build WindowsCore.sln -c Debug`，退出码 0）。
- 桌面测试：通过 - 12 + 23 + 106 = 141 个测试通过（`dotnet test WindowsCore.sln -c Debug --no-build`，退出码 0）。
- `git diff --check`：通过 - 退出码 0。
- TDD 红灯证据：新的后置适配器管理器测试失败，因为任务保持运行（`1 failed`）；新的运行中失败和重复搜索通知测试在生产修改前出现 3 个失败。修复后全部通过。

### 搜索冒烟证据

重建后的可执行文件干净启动，PID 24172，拥有本地引擎进程树。`GET /health` 通过，返回 `status=ok`，`musicdl_version=2.14.0`。关键词为 `周杰伦`；使用全部 5 个启用音源和结果数 10；未请求下载。

关键词通过 `WM_SETTEXT` 输入，搜索通过真实应用控件上的 `BM_CLICK` 激活。状态文本通过 `WM_GETTEXT` 读取；结果行通过 `LVM_GETITEMCOUNT` 读取；焦点通过 UIA 采样。

| 已用时间 | 状态 | ListView 行数 | 焦点运行时 ID |
|---:|---|---:|---|
| 0.29 秒 | `正在搜索：0/5 个音源完成，已找到 0 条结果。` | 0 | `42:131438` |
| 13.23 秒 | `正在搜索：1/5 个音源完成，已找到 10 条结果。` | 10 | `42:131438` |
| 15.09 秒 | `正在搜索：2/5 个音源完成，已找到 20 条结果。` | 20 | `42:131438` |
| 16.13 秒 | `正在搜索：3/5 个音源完成，已找到 20 条结果。` | 20 | `42:131438` |
| 19.04 秒 | `正在搜索：4/5 个音源完成，已找到 30 条结果。` | 30 | `42:131438` |
| 58.13 秒 | `搜索完成：5/5 个音源完成，找到 40 条结果。` | 40 | `42:131438` |

增量结果显示通过：行数在完成状态前依次从 0 增加到 10、20、30。轮询完成焦点通过：同一个焦点元素运行时 ID 在完成期间保持不变。自动化测试 `Search_timer_polls_incrementally_and_stops_after_completion` 直接验证搜索计时器在完成后禁用。应用 PID 24172 在 0.58 秒内正常关闭；之后没有 `MusicDLAccessible.exe` 或拥有的 `python.exe`/Uvicorn 进程残留。已检查的桌面设置恢复为冒烟测试前的值。

这次冒烟没有真实音源失败，因此它本身没有演练带有失败数据的运行任务。确切的运行中文案和失败后缀排除由 `Running_poll_with_failed_source_excludes_failure_suffix` 确定性覆盖；完成失败命名由 `Completed_poll_with_failures_includes_source_names` 覆盖。

托管 UIA 订阅了应用子树上的 `AutomationElement.NotificationEvent`。尽管应用代码尝试发送通知，它收到零个通知事件。因此这次 GUI 运行无法从外部统计运行时通知尝试次数。所需的尝试抑制由 MainForm 测试覆盖：三次相同的运行中轮询使状态尝试次数只从一个基线增加 1，而进度变化使其增加 2，可见状态始终与轮询值一致。这一运行时 UIA 事件可观察性仍是关注点，且未通过 NVDA/Narrator 人工验证。

未触发下载。NVDA、Narrator、纯键盘、高对比度和 DPI 检查保持待执行。

## 人工无障碍验证

- NVDA 便携启动：待执行
- NVDA 搜索/下载/取消/重试流程：待执行
- Narrator 便携启动：待执行
- Narrator 搜索/下载/取消/重试流程：待执行
- 纯键盘流程：待执行
- 高对比度：待执行
- DPI 缩放：待执行

人工检查尚未完成。在每个待执行项替换为观察到的通过证据，或替换为带复现数据的明确阻塞说明之前，不要将 MVP 描述为已发布或已通过无障碍认证。

## 2026-11-07 下载目录与编码热修复

### 找到的根因

1. Windows 受控文件夹访问允许普通 shell 写入 `Music\MusicDLAccessible`，但拒绝了引擎的 Python 进程。它也拒绝写入 `LocalAppData\MusicDLAccessible`。
2. 因此必须在引擎启动时探测默认下载目录，并把可写的引擎本地回退目录持久化到设置中。
3. 搜索元数据将文件扩展名规范化为 `.flac` 和 `.mp3`，但 `musicdl` 下载过滤期望 `flac` 和 `mp3`。这导致每个真实任务都在下载前被过滤掉。
4. 当控制台编码无法表示某些进度字符时，下载工作进程子进程也会失败。

### 修复

- 使用实际引擎 Python 进程探测配置的下载目录。
- 如果被拒绝，将设置切换到 `<engine-root>\downloads` 并保存回退目录。
- 将文件系统权限失败转换为可操作的中文错误，并提供更改目录和 Windows 安全中心指导。
- 强制下载工作进程使用 UTF-8 和 Python UTF-8 模式。
- 在把音频扩展名传给 `musicdl` 前移除前导点。

### 验证

- 引擎 pytest：通过 - 86 个测试通过。
- 桌面构建：通过 - 0 个警告，0 个错误。
- 桌面测试：通过 - 146 个测试通过（12 Models + 23 ApiClient + 111 Presentation）。
- 真实下载冒烟：通过。
  - 音源：`NeteaseMusicClient`。
  - 任务达到 100% 完成。
  - 写入字节：32,084,167。
  - 预期大小：31,819,259 字节。
  - 文件位于 `D:\000\codex\musicdl-accessible\engine\downloads\NULL - 346b3874-b694-47dc-b0ec-47c25516c2f2-NeteaseMusicClient.flac`。
  - 生效引擎下载目录：`D:\000\codex\musicdl-accessible\engine\downloads`。
  - 应用干净关闭，之后没有应用/Uvicorn/Python 进程残留。