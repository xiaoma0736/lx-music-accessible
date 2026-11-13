# 无障碍 CUE 编辑器

本项目面向屏幕阅读器用户，提供 Windows 平台的 CUE 歌曲列表编辑器。界面语言为简体中文。

## 里程碑状态

当前分支包含 Milestone 1 和 Milestone 2：

- **M1：** 提供 UI 无关的 CUE 解析、编辑操作、校验、编码检测和原子保存。
- **M2：** 提供 .NET Framework 4.8 WinForms 界面，可打开、检查、编辑、校验和保存现有 CUE 文档。
- **M3 未实现：** 不能导入音频、读取音频时长或元数据，也不能基于完整音频镜像创建 CUE。
- **M4 未实现：** 不能导入 TXT、LRC、CSV、TSV 等歌曲说明文档。
- **M5 未实现：** 最终无障碍验证和发布打包尚未完成。

M2 中的“新增曲目”只会在已打开 CUE 的可用 FILE 目标下新增曲目，不会创建音频。

## 构建和启动

在仓库根目录构建：

```powershell
dotnet build projects/accessible-cue-editor/AccessibleCueEditor.sln --configuration Debug --nologo
```

启动 WinForms 程序：

```powershell
projects\accessible-cue-editor\src\CueEditor\bin\Debug\net48\CueEditor.exe
```

程序目标平台为 Windows 和 .NET Framework 4.8。测试使用：

```powershell
dotnet test projects/accessible-cue-editor/AccessibleCueEditor.sln --configuration Debug --nologo
```

如果某些磁盘策略导致 `dotnet test` 报告 0 个测试，请把已跟踪的项目文件复制到受信任的本地路径后再测试。

## M2 支持的命令

### “文件”菜单

- **打开**：打开现有 CUE 文件（`Ctrl+O`）。
- **保存**：按当前路径和编码保存（`Ctrl+S`）。如果没有路径，会进入“另存为”。
- **另存为**：选择路径和编码（`Ctrl+Shift+S`）。
- **退出**：处理未保存更改后关闭程序。

### “曲目”菜单

- **编辑选中曲目**：编辑选中的全局曲目。
- **新增曲目**：在匹配的 FILE 目标下追加曲目；否则使用第一个 FILE 目标。曲目列表获得焦点时可用 `Insert`。没有可用目标或已到曲目 99 时会禁用。
- **删除选中曲目**：明确确认后删除选中全局曲目。曲目列表获得焦点时可用 `Delete`。
- **上移 / 下移**：在所属 FILE 内移动选中曲目（`Alt+Up` / `Alt+Down`）。

### “诊断”和“帮助”菜单

- **验证文档**：刷新校验并显示错误和警告数量。
- **键盘帮助**：显示快捷键（`F1`）。

曲目编辑支持曲目编号 1 到 99，曲目类型 `AUDIO`、`MODE1/2352`、`MODE2/2352`，以及 TITLE、PERFORMER、SONGWRITER、可选 INDEX 00 和必填 INDEX 01。专辑 TITLE 和 PERFORMER 可以编辑后应用。未知 CUE 命令、无关内容和既有换行风格会保留。

## 键盘快捷键

| 操作 | 按键 |
|---|---|
| 文件 > 打开 | `Ctrl+O` |
| 文件 > 保存 | `Ctrl+S` |
| 文件 > 另存为 | `Ctrl+Shift+S` |
| 曲目 > 新增曲目（曲目列表有焦点） | `Insert` |
| 曲目 > 删除选中曲目（曲目列表有焦点） | `Delete` |
| 曲目 > 上移 | `Alt+Up` |
| 曲目 > 下移 | `Alt+Down` |
| 帮助 > 键盘帮助 | `F1` |
| 激活菜单栏 | `Alt` 或 `F10` |
| 顶级菜单 | `Alt+F` 文件，`Alt+T` 曲目，`Alt+D` 诊断，`Alt+H` 帮助 |
| 菜单和命令 | 方向键；`Enter` 执行；`Esc` 取消 |
| 主界面控件 | `Tab` / `Shift+Tab` |
| 曲目编辑器确定 / 取消 | `Enter` / `Esc` |

选择曲目只改变选择状态，不会打开编辑器或修改文档。编辑必须通过菜单、按钮、双击等明确操作触发。曲目列表中的 `Delete` 一定要求确认，默认按钮是“否”。在专辑标题、表演者等可编辑字段中，`Insert` 和 `Delete` 保持普通文本编辑行为。未保存更改提示提供保存、放弃和取消，默认安全选项是“取消”。

## 编码选择

打开时会严格检测：含或不含 BOM 的 UTF-8、含 BOM 的 UTF-16 LE/BE、GB18030，以及使用系统默认代码页的 Windows ANSI。无效文本不会使用替换字符解码。

主界面显示当前编码。直接保存会保留打开时的编码。另存为提供以下选项：

- UTF-8 BOM
- 不含 BOM 的 UTF-8
- GB18030
- Windows ANSI

UTF-16 来源暂时不能作为另存为目标；对话框会显示当前工作区编码，并提供 UTF-8 BOM 作为默认选择。新文档默认使用 UTF-8 BOM、CRLF 换行和末尾换行。

## 备份行为

“保存时创建备份”默认启用。覆盖旧文件时，旧内容会保存为 `<原文件名>.cue.bak`。关闭备份后不会创建新备份；如果之前已有旧备份，成功保存后会删除同一路径对应的旧备份。

## 无障碍验证

自动化测试不能证明屏幕阅读器体验已经合格。发布前必须完成 `docs/accessibility/milestone-2-checklist.md` 中的讲述人、NVDA、键盘、UIA、高对比度和大文本检查。

## 引擎示例

```csharp
var loaded = CueStorage.Load(@"D:\Music\album.cue");
var issues = CueValidator.Validate(loaded.Document, loaded.Document.SourcePath);

if (!loaded.HasErrors)
{
    CueStorage.Save(
        loaded.Document,
        loaded.Document.SourcePath,
        loaded.SourceEncoding,
        true);
}
```
