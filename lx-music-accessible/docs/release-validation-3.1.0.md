# LX Music 无障碍版 3.1.0 发布验证记录

**状态：3.1.0 自动化发布候选（Release Candidate）。** 本轮完成了代码审查、版本升级、离线测试、发布构建和安装器生命周期 smoke；真实键盘、读屏和升级人工验收仍沿用 3.0.0 的待执行清单，未全部通过前不得标记为公开发布可访问。

## 发布范围与前提

- 产品版本：3.1.0；应用：.NET Framework 4.8 x64 原生 WinForms；发布：Windows x64。
- 3.1 的重点是音源侧：ikun / 坤音的 App 取流协议、Apple Music 搜索与 HLS、汽水音乐官方底层音源，以及卡密状态播报。
- 可执行文件名改为 `落雪音乐无障碍版V3.1.exe`；安装器升级时会移除 `落雪音乐无障碍版V3.0.exe` 与 `V2.0.exe`，避免同目录残留两个主程序。
- 其余运行时前提与 3.0 相同：.NET Framework 4.8（注册表 Release ≥ `528040`）、WebView2 Runtime（网页登录）、SAPI5/争渡/保益/Prism 任一语音后端（可选）。

## 3.1 主要变更

- **ikun / 坤音播放**：播放解析改走 `POST {API_URL}/app/getUrl`，请求体为 `{platform, musicId, quality, authst}`；平台映射 `qq/kugou/kuwo/wyy/apple/qishui`。旧脚本 `/lx/url` 返回的“购买卡密”提示音频不再进入播放链路，服务端 401/403 归类为卡密无效。
- **加密音频**：返回 `.mgg/.mflac/.qmc*` 且带 `ekey` 时下载并按 ekey 解密成本地音频，探测真实扩展名后再播放；解密失败按解析失败处理，不播放噪声。
- **Apple Music**：新增 iTunes Search 搜索入口（仅当启用 ikun 时可用，按港/台/美回退）；HLS 主/媒体清单解析、`EXT-X-MAP`/`EXT-X-KEY`/`BYTERANGE` 处理，未加密 fMP4 分片在本地合成为 `.m4a`。`SAMPLE-AES` + `skey`/`skd://` 的 FairPlay 流**明确拒绝**（不实现 DRM 规避），播放失败时回退其他平台同曲并播报具体原因。
- **汽水音乐**：作为第六个系统隐藏官方底层音源，提供搜索、歌曲信息映射、分类歌单、推荐歌单、电台、榜单与播放；随发行版附带本地 Node API 运行时（qishui-api commit `e409c10fe7441a10d370da7da61d62bbc1e5126c`，仅绑定 127.0.0.1）。本机汽水客户端已登录时优先取整曲，否则回退试听；运行时缺失时该源静默降级，不影响其他音源。
- **卡密与错误提示**：音源管理“测试”按卡密状态分别播报“卡密有效”“未购买或未配置卡密”“卡密无效或已过期”“卡密状态获取失败”；无卡密的免费脚本仍按加载校验判定，不会因“未配置卡密”被误判为不可用。
- **临时缓存回收**：解密音频、HLS 合成音频按“时间 + 数量”回收（7 天/300 个、14 天/200 个、30 天/300 个），避免长期使用后占满临时目录。
- **搜索与显示**：Apple Music 搜索单次请求 12 秒超时，避免共享 HttpClient 无限超时导致界面卡住；Apple Music 歌曲来源播报为“Apple Music”。

## 运行时、升级与安装器行为

- 安装器 `AppId` 与安装目录（`{autopf}\LXMusicAccessible`）保持不变，覆盖升级沿用 3.0 的卸载日志和用户数据（`%LocalAppData%\lxmusic`）。
- 3.1 载荷新增 `vendor\qishui\`（`node.exe`、`app.js`、`server.js`、签名桥、`module/`、`src/`、生产依赖 `node_modules`、`.env`、`LICENSE`、`THIRD_PARTY_NOTICES.md`、`QISHUI_API_VERSION`）。构建脚本对每个必需文件做存在性断言，并校验 `node.exe` 为 x64。
- 本地 API 运行时只监听回环地址；`.env` 仅配置 `HOST=127.0.0.1` 与播放回退下载允许的字节系域名。
- 卸载行为与 3.0 一致：普通卸载保留未知文件与用户数据，完全卸载移除安装目录；应用 `/uninstall` 便携清理路径仍只对带所有权清单的目录生效。

## LX 音源与官方平台

- 搜索支持网易云、QQ、酷狗、酷我、咪咕、汽水音乐，以及仅 ikun 可用的“IKUN·苹果音乐”。
- 官方分类歌单与排行榜支持网易云、QQ、酷狗、酷我、咪咕、汽水音乐六个平台。
- ikun 的 `SupportedSources` 过滤对六平台放宽：脚本未声明 `qishui`/`apple` 时也能进入新协议，避免被提前挡回旧脚本。
- 自动回退列表只包含官方平台 ID；脚本音源（含 ikun）由 `GetPlayUrlCoreAsync` 按平台统一遍历，避免脚本 ID 挤占回退预算。

## 3.1.0 产物

SHA-256 均为小写。`release-manifest.json` 的 `payloadScope=complete-framework-dependent-application-payload`，记录 741 个载荷文件和下列两个产物；构建脚本已独立复核全部哈希。

| 产物 | 字节 | SHA-256 |
| --- | ---: | --- |
| `LXMusicAccessible-3.1.0-win-x64-framework-dependent.zip` | 51,951,990 | `f2e197731f0079db276edf24f8752f8f5e8e93e168cfe5f657598fb07635a898` |
| `LXMusicAccessible-Setup-3.1.0-win-x64.exe` | 36,446,906 | `6f4442fdcfa203fcd4e32c6d81bcd7fdf9ab6acf9462ed85b0e82c25d45f1037` |
| `release-manifest.json`（清单，不入哈希清单） | 205,165 | — |

清单运行时元数据：`version=3.1.0`、`runtime=win-x64`、`framework=net48`、`sqliteVersion=3.53.3`；冻结时间 `2026-12-04T15:59:38.0000000+00:00`（发布输入最新提交 `dd706b3`）。体积较 3.0 增长主要来自随附的 Node 运行时与汽水 API 生产依赖。

## 自动化回归与质量门

- `dotnet build src/LXMusicAccessible.sln -c Release`：0 warning / 0 error（Release 下 warnings-as-errors 生效）。
- `dotnet test src/LXMusicAccessible.sln -c Release --no-build --no-restore`：**executed 853，passed 853，failed 0，skipped 0**。新增覆盖：`KunyinMediaBackendTests`（平台映射、六平台请求体、不支持平台不发请求、429 重试）、`HlsPlaybackTests`（清单解析、BYTERANGE、FairPlay 识别、未加密合成）、`AppleMusicSearchServiceTests`、`SourceCompatibilityTests`、`TempAudioCacheTests`；`MusicPlayerBackgroundTests` 增加提示音频拦截用例。
- `powershell -NoProfile -ExecutionPolicy Bypass -File build_release.ps1`：exit 0。11 个原生映像（含 `vendor\qishui\node.exe`）均为 x64，SQLite 实测 3.53.3（基线 3.50.2），ZIP 载荷、版本号（3.1.0）和 SHA-256 复核通过；首装、升级、保留卸载、完全卸载 smoke 全部通过。
- 依赖审计（`verify.ps1` 步骤 2）与文本检查（`scripts/check-text.ps1`，277 个 tracked 文本文件）通过；`git diff --check` 通过。
- 构建环境注记：本机到 github.com 的 HTTPS 被代理拦截（`CONNECT tunnel failed, 502`），`fetch-qishui-runtime.ps1` 的 `git clone` 因此失败；改为先用 SSH 克隆同一仓库到 `%TEMP%\lxmusic-qishui-api`，脚本再按 commit 校验并检出 `e409c10`。这是环境限制，不是脚本缺陷；npm 依赖安装曾出现一次长时间无响应，重试后 830ms 完成，构建本身不受影响。

## 已知限制

- **Apple Music 的 FairPlay 流不可播放**：`SAMPLE-AES` 加密需要授权密钥，本实现不解密 DRM。表现为该曲目秒级失败并回退其他平台同曲，失败文案会说明是版权保护导致。
- **汽水整曲依赖本机客户端**：未安装或未登录汽水客户端时只能拿到试听片段；这是服务端策略，不是应用缺陷。
- **ikun 需要有效卡密**：未购买、过期或网络异常时按对应文案播报，不再播放提示音频。
- 3.0 记录中的真实键盘、Narrator/NVDA/JAWS 与六平台人工浏览验收仍未执行；3.1 的变更集中在音源与播报文案，建议在公开发布前至少补做一次 ikun 播放、Apple 搜索与汽水推荐/电台的读屏走查。

## 最终发布签署

| 角色 | 名称 | 日期 | 结论 |
| --- | --- | --- | --- |
| 自动化发布验证 | Codex ticket owner | 2026-12-05 | 通过；产物冻结为 3.1.0 Release Candidate |
| 真实键盘验收 | 待指定 | 待定 | 未运行 |
| 读屏验收（Narrator/NVDA/JAWS） | 待指定 | 待定 | 未运行 |
| 发布批准 | 待指定 | 待定 | 未批准 |
