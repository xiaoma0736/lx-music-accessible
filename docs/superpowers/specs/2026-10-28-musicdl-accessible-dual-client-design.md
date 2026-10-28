# musicdl Accessible 双端应用一期设计

日期：2026-10-28  
状态：已确认  
范围：一期设计，不包含实现代码

## 1. 背景与目标

本项目基于 [CharlesPikachu/musicdl](https://github.com/CharlesPikachu/musicdl) 做一个面向个人使用的电脑 / Android 双端音乐搜索与下载工具。

musicdl 当前为纯 Python 项目，版本基准为 `2.14.0`，包含约 30 个音源模块和 19 个第三方站点模块，上游接口维护频繁。因此，本项目不把 musicdl 直接嵌入 UI，也不在 UI 层直接依赖其内部数据结构，而是把它作为独立音源引擎，通过适配层封装。

一期核心目标是：

1. Windows 端可由 NVDA 屏幕阅读器完整操作。
2. Android 端可由 TalkBack 完整操作。
3. Windows 端承载 musicdl 引擎，负责真实搜索、解析和下载。
4. Android 端作为局域网远程客户端，可搜索、管理下载任务，并手动把已完成歌曲拉取到手机。
5. 通过独立 Engine Adapter 持续同步 musicdl 上游维护和更新。

## 2. 重要约束

### 2.1 非商业约束

上游 musicdl 使用 PolyForm Noncommercial 1.0.0 许可证，并明确禁止商业用途和未经许可再分发打包后的衍生版本。

因此一期定位为：

- 个人使用；
- 学习研究用途；
- 非商业；
- 不公开发布安装包；
- 不捆绑、转售或商业分发。

如后续需要公开发布，必须先重新处理授权与合规问题。

### 2.2 移动端约束

一期 Android 端不本地运行 musicdl，也不直接实现 musicdl 音源解析。Android 只通过局域网访问 Windows Engine Service。

理由：

- musicdl Python 依赖较复杂，包含网络、加密、媒体、Widevine、Node.js 相关依赖，Android 打包风险高；
- 上游接口经常变化，集中在一处维护更稳定；
- 第一期优先保证 NVDA 和 TalkBack 的可用性，而不是追求手机完全独立。

### 2.3 上游可变性

musicdl 上游经常修复或废弃音源接口。单个音源可能因为平台变化、Cookie、地区网络或反爬策略失效。应用必须把这类失败限制在单个任务或单个音源内，不能影响整个应用。

## 3. 一期范围

### 3.1 明确支持

- Windows 10 / 11 桌面端；
- Android 10 或更高版本；
- Windows 端 NVDA；
- Android 端 TalkBack；
- Windows 局域网 Engine Service；
- Android 局域网远程控制；
- Android 手动拉取已完成歌曲；
- 默认五大核心音源；
- 后续可选启用其他 musicdl 音源。

### 3.2 默认音源

一期默认启用 musicdl 默认核心音源：

- MiguMusicClient
- NeteaseMusicClient
- QQMusicClient
- KuwoMusicClient
- QianqianMusicClient

其他音源默认不启用，用户可以在设置中根据需要启用。

### 3.3 明确不做

一期明确不做：

- Android 本地运行 musicdl；
- Android 本地音源解析；
- iOS 客户端；
- 完整音乐播放器；
- 账号系统；
- 云同步；
- 公网远程访问；
- 自动把所有歌曲同步到手机；
- 商业发布或公开分发安装包；
- 承诺所有 musicdl 音源永远可用。

## 4. 总体架构

```text
Android TalkBack Client
  Kotlin + Jetpack Compose
        ↓ LAN API / Events
Windows NVDA Client
  .NET Framework 4.8 WinForms
        ↓ Local HTTP API
musicdl Engine Service
  Python + FastAPI / Flask
        ↓ Adapter
musicdl
        ↓ Upstream Sync
musicdl GitHub / PyPI
```

Windows 应用包含两个主要进程：

1. WinForms UI 进程；
2. Python Engine Service 进程。

UI 不直接调用 musicdl。所有搜索、下载、任务、设置、事件均通过本地 API 完成。

## 5. 技术选型

### 5.1 Windows

已确认选择：

- .NET Framework 4.8；
- WinForms；
- C# 7.3；
- `HttpClient`；
- Newtonsoft.Json 或 System.Text.Json NuGet 包。

选择理由：

- NVDA 对传统 WinForms 标准控件支持成熟；
- `MainMenu` / `MenuItem` 和 `ContextMenu` / `MenuItem` 可保留传统 Windows 菜单行为；
- ListView、ListBox、TextBox、Button、CheckBox、ComboBox 等控件的无障碍行为更稳定；
- 焦点和 Tab 键行为可预测；
- 相比 WPF、Electron、WebView 或 MAUI，一期 NVDA 风险更低。

已知取舍：

- UI 风格偏传统；
- 不能自由使用最新 .NET API 和 C# 语法；
- 后续如迁移 .NET 8，需要升级 UI 层。

为降低迁移成本，业务模型、API 客户端和核心逻辑应与 WinForms UI 分离。

### 5.2 Engine

- Python 3.11 或 3.12；
- musicdl 作为固定版本依赖；
- FastAPI 或 Flask；
- SSE 或 WebSocket 推送事件；
- 本地任务管理器；
- 独立 musicdl Adapter。

### 5.3 Android

- Kotlin；
- Jetpack Compose；
- Retrofit 或 Ktor Client；
- DataStore；
- MediaStore；
- WorkManager 或前台服务；
- Material 组件与系统无障碍语义。

## 6. 仓库结构建议

```text
musicdl-accessible/
  docs/
  contracts/
    openapi.yaml
    events.md
    source-status.md
  engine/
    app.py
    api/
    musicdl_adapter/
    task_manager/
    config/
    updater/
  desktop/
    src/
      Desktop.UI/
      Desktop.Core/
      Desktop.ApiClient/
      Desktop.Models/
    tests/
  android/
    app/
  tests/
    engine/
    upstream-compat/
  scripts/
    check_upstream.py
    run_source_health.py
```

分层要求：

- `Desktop.UI` 只包含 WinForms 界面；
- `Desktop.Models` 定义歌曲、任务、错误、设置等稳定模型；
- `Desktop.ApiClient` 封装访问 Engine 的 HTTP 客户端；
- `Desktop.Core` 放配置、状态机和工具逻辑；
- Android 和 Windows 都依赖统一 API Contract；
- 任何 UI 不得直接 import 或引用 musicdl 内部模块。

## 7. 功能需求

## 7.1 Windows 端功能

### 引擎与下载

- 启动和停止本地 Engine Service；
- 显示引擎状态；
- 执行关键词搜索；
- 展示搜索结果；
- 创建下载任务；
- 展示下载队列；
- 取消任务；
- 重试失败任务；
- 查看失败原因；
- 查看下载历史；
- 打开保存目录；
- 复制错误信息；
- 配置下载目录；
- 配置文件命名模板；
- 配置重复文件策略；
- 配置并发数；
- 配置超时时间；
- 配置代理；
- 配置 Cookie；
- 启用或禁用音源。

### 下载任务状态

任务必须包含以下状态：

- 等待中；
- 解析中；
- 下载中；
- 已完成；
- 失败；
- 已取消。

下载进度应展示：

- 百分比；
- 已下载大小；
- 总大小；
- 当前速度；
- 预计剩余时间；
- 失败原因。

### 局域网服务

- 显示局域网地址；
- 显示端口；
- 显示配对码或访问 Token；
- 允许或禁止 Android 连接；
- 显示已连接设备；
- 断开未授权连接；
- 只监听局域网，不暴露公网。

### 设置持久化

至少持久化：

- 下载目录；
- 并发数；
- 超时时间；
- 代理；
- Cookie；
- 文件命名模板；
- 重复文件策略；
- 启用的音源；
- Android 访问 Token；
- 日志级别；
- 界面语言；
- 主题或高对比度相关偏好。

## 7.2 Android 端功能

### 连接 Windows

- 首次启动提供连接向导；
- 手动输入主机地址或 IP；
- 手动输入端口；
- 输入配对码或 Token；
- 保存连接配置；
- 测试连接；
- 修改连接；
- 断开连接；
- 重新连接。

连接状态至少包括：

- 未连接；
- 正在连接；
- 已连接；
- 引擎不可用；
- Token 失效；
- 网络不可达。

### 搜索

- 输入关键词；
- 选择或过滤音源；
- 展示搜索结果；
- 单选结果；
- 多选结果；
- 全选；
- 清空选择；
- 添加到下载队列；
- 显示音源失败原因；
- 单个音源失败不影响其他音源。

搜索结果字段包括：

- 标题；
- 歌手；
- 专辑；
- 音源；
- 音质；
- 文件类型；
- 时长；
- 稳定 ID；
- 是否可下载。

### 下载任务管理

- 查看下载队列；
- 查看任务状态；
- 查看进度；
- 取消任务；
- 重试任务；
- 刷新任务；
- 查看失败原因；
- 查看已完成任务。

### 手动拉取歌曲到手机

已完成任务必须提供显式的“下载到手机”操作。

拉取过程显示：

- 文件大小；
- 已下载大小；
- 百分比；
- 当前速度；
- 失败原因。

要求：

- 不申请“所有文件访问”权限；
- 使用 MediaStore 保存到公共音乐目录，例如 `Music/应用名/`；
- 默认跳过已存在文件；
- 用户可选择覆盖或重命名；
- 支持取消；
- 支持重试；
- 支持“仅 Wi-Fi 拉取”；
- 拉取必须是显式操作，不能因列表滚动、获得焦点或后台刷新自动触发。

## 8. 上游同步方案

## 8.1 版本锁定

应用必须记录当前使用的 musicdl 版本：

- 上游版本号；
- 上游 commit SHA 或 tag；
- 最近同步时间；
- 已知问题；
- 本地兼容层说明；
- 是否属于 stable 或 beta 引擎。

默认稳定版应锁定明确版本，例如：

```text
musicdl == 2.14.0
```

测试渠道可以跟踪较新的上游版本。

## 8.2 适配层隔离

UI 和任务系统不得直接依赖 musicdl 内部结构。所有数据必须由 Adapter 转换成应用自己的稳定模型。

Adapter 负责转换：

- 搜索结果；
- 下载地址；
- 音质；
- 任务进度；
- 错误；
- Cookie 配置；
- 代理配置；
- 音源状态；
- 日志。

## 8.3 上游检查

建立脚本或 CI 任务检查：

- GitHub Release；
- GitHub Tag；
- 上游 commit；
- PyPI 版本。

发现新版本时创建更新 issue 或 PR。

## 8.4 上游升级流程

每次升级上游前必须检查：

1. 搜索是否成功；
2. 是否能获取下载地址；
3. 是否能开始下载；
4. Cookie 逻辑是否变化；
5. 代理逻辑是否变化；
6. 错误结构是否变化；
7. 单音源失败是否被隔离；
8. 日志是否可诊断；
9. 是否需要标记为 beta。

测试通过后进入 stable。测试未通过但希望提前试用的版本进入 beta。

## 8.5 音源健康检查

默认音源需要定期检查：

- Migu；
- Netease；
- QQ Music；
- Kuwo；
- Qianqian。

检查项：

- 搜索是否成功；
- 是否能解析下载地址；
- 是否能开始下载；
- 是否需要 Cookie；
- 是否出现限流；
- 错误是否能归类。

健康检查必须控制频率，不得高频请求目标平台。

## 9. API 设计

一期至少提供以下接口：

```http
GET  /health
GET  /sources
POST /search
POST /downloads
GET  /downloads
GET  /downloads/{taskId}
POST /downloads/{taskId}/cancel
POST /downloads/{taskId}/retry
GET  /downloads/{taskId}/file
GET  /events
GET  /settings
PUT  /settings
```

### 9.1 `GET /health`

返回：

- 服务是否可用；
- 引擎版本；
- 应用 API 版本；
- 当前启用音源；
- 任务系统状态。

### 9.2 `GET /sources`

返回音源列表：

```json
[
  {
    "id": "NeteaseMusicClient",
    "display_name": "网易云音乐",
    "enabled": true,
    "requires_cookie": false,
    "status": "unknown"
  }
]
```

### 9.3 `POST /search`

请求：

```json
{
  "keyword": "keyword",
  "sources": ["NeteaseMusicClient", "MiguMusicClient"],
  "limit_per_source": 5
}
```

响应应包含每个音源的独立成功或失败结果。

### 9.4 `POST /downloads`

支持一个或多个歌曲任务。

```json
{
  "items": [
    {
      "source": "NeteaseMusicClient",
      "song_id": "stable-song-id",
      "title": "song title",
      "artists": ["artist"],
      "album": "album",
      "quality": "standard"
    }
  ]
}
```

### 9.5 下载任务

任务对象至少包括：

```json
{
  "task_id": "uuid",
  "source": "NeteaseMusicClient",
  "title": "song title",
  "artists": ["artist"],
  "album": "album",
  "quality": "standard",
  "status": "downloading",
  "progress": 45,
  "downloaded_bytes": 12345678,
  "total_bytes": 27123456,
  "speed_bytes_per_second": 2100000,
  "error_code": null,
  "error_message": null,
  "created_at": "2026-10-28T10:00:00Z",
  "completed_at": null,
  "file_path": null
}
```

### 9.6 `GET /events`

事件流应支持：

- `search.completed`；
- `search.source_failed`；
- `download.started`；
- `download.progress`；
- `download.completed`；
- `download.failed`；
- `download.cancelled`；
- `engine.status_changed`；
- `source.status_changed`。

## 10. 文件与元数据

### 10.1 保存目录

Windows 端允许用户自定义下载目录。

Android 端保存到系统媒体库：

```text
Music/应用名/
```

不申请“所有文件访问”权限。

### 10.2 文件命名

支持命名模板，例如：

```text
{artist} - {title}
{title} - {artist}
{source}/{artist}/{album}/{title}
```

必须处理非法路径字符。

### 10.3 重复文件策略

- 跳过；
- 覆盖；
- 自动重命名。

默认策略：

- Windows 下载：跳过；
- Android 拉取：跳过。

### 10.4 元数据

如果音源提供，则尝试写入或关联：

- 标题；
- 歌手；
- 专辑；
- 音源；
- 封面；
- 歌词。

元数据写入失败不应导致音频文件被判定为下载失败，但必须在任务详情中提示。

## 11. Windows 无障碍需求

## 11.1 技术原则

- 使用标准 WinForms 控件；
- 避免重度自绘控件；
- 保证键盘可完成全部流程；
- 使用清晰的 `AccessibleName`；
- 明确设置 `TabIndex`；
- 状态变化必须可被 NVDA 感知；
- 不依赖颜色、位置或图标表达唯一信息。

## 11.2 控件命名

所有可操作控件必须有简短准确的语义名称。

禁止在 `AccessibleName` 中重复控件类型，例如：

- “搜索按钮”；
- “结果列表”；
- “设置按钮”。

应使用：

- “搜索”；
- “搜索结果”；
- “设置”。

`AccessibleDescription` 不应滥用，只用于对理解操作确实必要的补充。

## 11.3 键盘操作

以下操作必须能不使用鼠标完成：

- 搜索；
- 阅读结果；
- 选择结果；
- 添加下载；
- 查看队列；
- 取消任务；
- 重试任务；
- 打开设置；
- 修改设置；
- 处理错误；
- 打开保存目录。

要求：

- `Tab` / `Shift+Tab` 顺序符合任务流；
- `Enter` 触发主操作；
- `Space` 用于复选框或按钮；
- `Esc` 可取消或关闭弹窗；
- 列表支持方向键；
- 菜单支持 `Alt`、`F10`、助记符、方向键和 `Enter`；
- 焦点移动不触发网络请求或下载。

## 11.4 菜单

Windows 主菜单使用：

- `MainMenu`；
- `MenuItem`。

右键菜单使用：

- `ContextMenu`；
- `MenuItem`。

不默认使用 `MenuStrip` 或 `ContextMenuStrip`。

必须验证：

- `Alt`；
- `F10`；
- 快捷键；
- 助记符；
- 方向键；
- NVDA 菜单朗读。

## 11.5 列表

- 搜索结果使用 `ListView`；
- 下载队列使用 `ListView`；
- 需要整体朗读的长文本项可使用 `ListBox`；
- 列表必须提供清晰列头；
- 选中项不触发真实操作；
- 操作必须通过按钮、菜单、回车或快捷键显式触发。

## 11.6 状态与错误

下载进度必须有文本状态，例如：

```text
下载中：45%，12.3 MB / 27.1 MB，速度 2.1 MB/s
```

错误提示必须包含：

- 哪个任务失败；
- 哪个音源失败；
- 错误类型；
- 可读原因；
- 建议操作。

不允许只使用红色、图标或声音表达错误。

## 11.7 焦点

- 弹窗打开后焦点进入弹窗；
- 弹窗关闭后焦点返回触发控件；
- 删除或失败后焦点回到可预测位置；
- 后台刷新不得抢焦点；
- 禁止焦点移动触发下载；
- `Panel`、`GroupBox`、`TableLayoutPanel` 等容器默认不进入 Tab 链。

## 11.8 Windows 无障碍验收

NVDA 用户必须能独立完成：

1. 启动应用；
2. 查看引擎状态；
3. 输入关键词；
4. 搜索；
5. 阅读搜索结果；
6. 选择一个或多个结果；
7. 添加到下载队列；
8. 查看下载进度；
9. 取消任务；
10. 重试失败任务；
11. 修改设置；
12. 理解错误；
13. 打开保存目录；
14. 查看 Android 连接状态。

## 12. Android 无障碍需求

## 12.1 技术原则

- 使用 Jetpack Compose 原生语义；
- 每个可操作控件有简短准确语义名称；
- 不重复控件类型词；
- 装饰图标不应暴露给 TalkBack；
- 列表使用稳定 key；
- 状态使用可见文本和 live region；
- 不只依赖 Toast；
- 触控目标不小于 48dp；
- 支持系统字体缩放；
- 支持高对比度。

## 12.2 页面与返回

- 系统 Back 必须逐级返回；
- 不得从子页面直接退出应用；
- 从详情页返回列表时恢复原列表项焦点；
- 原列表项被删除时，焦点回退到相邻项或可预测控件；
- 保存 `LazyListState`；
- 避免列表刷新导致 TalkBack 焦点乱跳。

## 12.3 状态提示

必须同时提供：

- 可见状态文本；
- live region 或适当的无障碍公告；
- 明确错误原因；
- 明确下一步操作。

至少覆盖：

- 连接成功；
- 连接失败；
- Token 失效；
- 搜索开始；
- 搜索完成；
- 部分音源失败；
- 添加任务成功；
- 下载完成；
- 下载失败；
- 手机拉取开始；
- 手机拉取完成；
- 手机拉取失败；
- 存储空间不足。

## 12.4 Android 无障碍验收

TalkBack 用户必须能独立完成：

1. 首次连接 Windows；
2. 保存连接；
3. 重新连接；
4. 搜索；
5. 阅读搜索结果；
6. 选择结果；
7. 添加下载任务；
8. 查看任务进度；
9. 取消任务；
10. 重试失败任务；
11. 打开已完成列表；
12. 手动拉取歌曲到手机；
13. 查看保存结果；
14. 从子页面返回并保持焦点可预测。

## 13. 安全与隐私

## 13.1 局域网安全

- 默认只监听局域网；
- 不提供公网穿透；
- 使用配对码或访问 Token；
- 未授权请求返回明确错误；
- 可查看和撤销已连接设备；
- 引擎日志不默认输出 Cookie；
- 设置页中的 Cookie 默认脱敏显示。

## 13.2 文件安全

- 不得根据用户输入直接拼接不安全路径；
- 文件名必须清理非法字符；
- Android 不申请“所有文件访问”权限；
- 下载目录必须限制在用户配置的根目录内；
- API 文件接口只能访问任务对应的已完成文件。

## 13.3 日志与隐私

日志可包含：

- 时间；
- 音源；
- 操作；
- 任务 ID；
- 状态；
- 错误类型；
- 网络错误摘要。

日志默认不得包含：

- Cookie；
- Token；
- 完整请求头；
- 用户本机路径的敏感信息超过必要范围。

## 14. 错误处理

错误必须分类：

- 网络不可达；
- 引擎未运行；
- Token 失效；
- 音源不可用；
- 搜索失败；
- 解析失败；
- 无可下载音质；
- Cookie 失效；
- 下载中断；
- 文件已存在；
- 磁盘空间不足；
- 文件写入失败；
- Android 存储权限不足；
- Android 网络受限。

错误提示应包含：

- 任务名；
- 音源；
- 错误类型；
- 可读原因；
- 建议操作；
- 任务 ID 或日志引用。

## 15. 开发计划

## 阶段 0：设计确认与授权确认

预计：1 周

任务：

- 确认一期只支持 Android；
- 确认非商业、个人使用；
- 确认默认音源；
- 确认 Windows 使用 .NET Framework 4.8 WinForms；
- 确认 Android 手动拉取文件；
- 编写无障碍验收清单。

产出：

- 设计文档；
- API 草案；
- 无障碍验收清单；
- 授权说明。

## 阶段 1：Engine Adapter 与本地 API

预计：2～3 周

任务：

- 初始化 engine 项目；
- 锁定 musicdl 版本；
- 实现 musicdl Adapter；
- 定义统一歌曲模型；
- 定义统一错误模型；
- 实现搜索 API；
- 实现下载任务管理；
- 实现进度事件；
- 实现 Token 校验；
- 实现上游版本检查脚本；
- 编写基础测试。

验收：

- 引擎可独立搜索默认音源；
- 可创建、取消、重试下载任务；
- 可读取任务状态和进度；
- 单音源失败不影响整体服务；
- 未授权请求被拒绝。

## 阶段 2：Windows WinForms MVP

预计：3～5 周

任务：

- 创建 .NET Framework 4.8 WinForms 项目；
- 分离 UI、Models、ApiClient、Core；
- 实现主窗口；
- 实现搜索页；
- 实现搜索结果列表；
- 实现批量选择；
- 实现添加下载；
- 实现下载队列；
- 实现任务进度；
- 实现取消和重试；
- 实现设置页；
- 实现 Cookie 和代理配置；
- 实现局域网连接信息页；
- 实现 `MainMenu` / `ContextMenu`；
- 完成基础 NVDA 适配。

验收：

- 不使用鼠标可完成搜索到下载；
- NVDA 可读所有控件和状态；
- Tab 顺序稳定；
- 进度和错误可读；
- 设置可保存并生效；
- 弹窗焦点行为正确。

## 阶段 3：Android 远程客户端 MVP

预计：3～5 周

任务：

- 创建 Kotlin + Jetpack Compose 项目；
- 实现连接向导；
- 实现 Token 或配对码；
- 实现搜索页；
- 实现搜索结果列表；
- 实现批量选择；
- 实现添加任务；
- 实现下载队列；
- 实现已完成列表；
- 实现手动拉取文件；
- 实现 MediaStore 保存；
- 实现 Wi-Fi 限制；
- 实现 TalkBack 基础适配。

验收：

- TalkBack 可完成连接、搜索、添加任务、查看进度和拉取文件；
- 列表刷新不导致焦点乱跳；
- 返回上一页焦点可预测；
- 断连和失败状态明确；
- 文件保存成功后用户能确认。

## 阶段 4：无障碍与稳定性加固

预计：2～3 周

任务：

- NVDA 全流程测试；
- TalkBack 全流程测试；
- 高对比度测试；
- 字体缩放测试；
- 键盘导航测试；
- 弱网测试；
- 断连重连测试；
- 引擎崩溃恢复测试；
- 上游升级回归测试；
- 修复阻断性问题。

## 阶段 5：整理与个人发布

预计：1～2 周

任务：

- 编写安装说明；
- 编写 Windows 防火墙说明；
- 编写 Android 连接说明；
- 编写上游同步说明；
- 编写无障碍使用说明；
- 记录已知限制；
- 生成个人使用构建。

## 16. 测试策略

## 16.1 Engine 测试

- Adapter 单元测试；
- API 集成测试；
- 任务状态机测试；
- Token 鉴权测试；
- 断连重连测试；
- 上游版本兼容测试；
- 默认音源健康检查。

## 16.2 Windows 测试

- UI 自动化测试；
- API Client 测试；
- 设置持久化测试；
- 键盘导航测试；
- NVDA 手工测试；
- 高对比度测试；
- DPI 缩放测试；
- 弹窗焦点测试。

## 16.3 Android 测试

- API Client 测试；
- 连接状态测试；
- 文件下载测试；
- MediaStore 保存测试；
- Compose UI 测试；
- TalkBack 手工测试；
- 字体缩放测试；
- 弱网测试；
- 返回焦点测试。

## 17. 风险与对策

| 风险 | 影响 | 对策 |
|---|---|---|
| musicdl 上游接口变化 | 音源失效 | 适配层隔离、版本锁定、升级测试、stable/beta 分离 |
| 单音源反爬或限流 | 搜索或下载失败 | 错误隔离、健康检查、明确错误提示 |
| NVDA 与 WinForms 细节不兼容 | 桌面不可用 | 只用标准控件、早期真实 NVDA 测试 |
| TalkBack 焦点不稳定 | Android 不可用 | 稳定列表 key、返回焦点恢复、真实 TalkBack 测试 |
| Android 拉取文件受网络影响 | 文件不完整 | 文本进度、取消重试、失败原因、Wi-Fi 限制 |
| Cookie 或代理配置复杂 | 用户无法使用音源 | 分音源配置、状态提示、测试连接 |
| 上游许可证限制 | 不能商业分发 | 一期仅个人使用，不公开发布安装包 |
| Python 引擎进程崩溃 | 任务中断 | UI 独立进程、自动检测、可重启、任务状态持久化 |

## 18. 成功标准

一期成功的最低标准：

1. Windows NVDA 用户能独立完成搜索和下载；
2. Android TalkBack 用户能独立连接 Windows、搜索、添加任务和拉取文件；
3. 默认五大音源在健康检查中可控；
4. 单个音源失败不影响其他音源和任务；
5. 上游版本更新有明确记录和兼容性测试；
6. 引擎异常不会导致 Windows UI 直接崩溃；
7. 应用只做个人非商业使用；
8. 所有关键状态和错误对屏幕阅读器可感知。

## 19. 后续可选方向

二期或之后可考虑：

- Android 本地直连少量高频音源；
- iOS 客户端；
- 播放器功能；
- 歌词浏览；
- Windows / Android 文件同步策略；
- 更多音源；
- 自动更新；
- 公网安全远程访问；
- 从 .NET Framework 4.8 迁移到现代 .NET。

这些不在一期范围内。
