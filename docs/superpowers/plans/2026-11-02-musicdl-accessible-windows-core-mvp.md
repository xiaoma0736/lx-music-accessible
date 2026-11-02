# musicdl Accessible Windows Core MVP Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax.

**Goal:** Build the .NET Framework 4.8 WinForms client that connects to the Engine MVP and lets NVDA users complete connection, search, download, queue, cancel, retry, and progress workflows.

**Architecture:** Separate Models, ApiClient, Presentation, and WinForms UI projects. The UI owns only control creation, focus, selection, and announcements; `MainPresenter` owns workflow state; `EngineClient` owns HTTP; the Python engine owns musicdl.

**Tech Stack:** .NET Framework 4.8, C# 7.3, WinForms, `HttpClient`, Newtonsoft.Json 13, xUnit 2, Visual Studio MSBuild 17 / .NET SDK build support.

## Scope

This plan covers the Windows Core MVP only:

- LAN engine connection settings: base URL and token;
- health and source display;
- keyword search;
- search result selection and batch download;
- download queue polling;
- cancel and retry;
- progress and error state;
- keyboard and NVDA-first WinForms interaction.

It does not cover Cookie/proxy editors, lyrics settings, packaging/installer, iOS/Android, or live musicdl source certification. Those are separate plans.

## Global Constraints

- Target framework is exactly `net48`; language version is `C# 7.3`.
- UI framework is WinForms with standard controls; do not use WPF, WebView, MAUI, Electron, or heavily owner-drawn controls.
- Main menus use `MainMenu` / `MenuItem`; context menus use `ContextMenu` / `MenuItem`; suppress obsolete warning `CS0618` for this deliberate accessibility choice.
- Engine endpoint default is `http://127.0.0.1:8765`; every protected request sends `X-Engine-Token`.
- Focus movement, list selection, timer polling, and text changes must not start search or download work.
- Search, add to queue, cancel, retry, and connection test happen only through explicit controls or shortcuts.
- Timers must not steal focus.
- Every actionable control has a concise `AccessibleName` that does not repeat the control type.
- `Panel`, `GroupBox`, `TableLayoutPanel`, labels, and noninteractive status text are not Tab stops unless the user must reach them.
- All UI-facing JSON keys use `snake_case`.
- Do not log or display the token in full.

## File Structure

```text
musicdl-accessible/desktop/
  WindowsCore.sln
  Directory.Build.props
  global.json
  src/
    Desktop.Models/
      Desktop.Models.csproj
      EngineInfo.cs
      EngineSettings.cs
      SearchModels.cs
      SourceInfo.cs
      TaskModels.cs
    Desktop.ApiClient/
      Desktop.ApiClient.csproj
      EngineApiException.cs
      EngineClient.cs
      IEngineClient.cs
    Desktop.UI/
      Desktop.UI.csproj
      Program.cs
      Forms/MainForm.cs
      Presentation/IMainView.cs
      Presentation/MainPresenter.cs
      Settings/AppSettingsStore.cs
  tests/
    Desktop.ApiClient.Tests/
      Desktop.ApiClient.Tests.csproj
      FakeHttpHandler.cs
      EngineClientTests.cs
    Desktop.Presentation.Tests/
      Desktop.Presentation.Tests.csproj
      FakeEngineClient.cs
      FakeMainView.cs
      MainPresenterTests.cs
```

---

### Task 1: Create the net48 WinForms solution baseline

**Files:**
- Create: `musicdl-accessible/desktop/global.json`
- Create: `musicdl-accessible/desktop/Directory.Build.props`
- Create: `musicdl-accessible/desktop/WindowsCore.sln`
- Create: five initial `.csproj` files listed in Tasks 1–2.
- Create: `src/Desktop.UI/Program.cs`.

**Interfaces:**
- Produces buildable projects: `Desktop.Models`, `Desktop.ApiClient`, `Desktop.UI`, and two test projects.
- Produces solution build command `dotnet build WindowsCore.sln`.

- [ ] Step 1: Create `global.json` pinning an installed SDK:

```json
{
  "sdk": {
    "version": "8.0.419",
    "rollForward": "latestFeature"
  }
}
```

- [ ] Step 2: Create `Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>7.3</LangVersion>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>
    <GenerateBindingRedirectsOutputType>true</GenerateBindingRedirectsOutputType>
    <NoWarn>$(NoWarn);CS0618</NoWarn>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="All" />
  </ItemGroup>
</Project>
```

- [ ] Step 3: Create the four SDK-style `.csproj` files.

`Desktop.Models.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>Desktop.Models</RootNamespace>
  </PropertyGroup>
</Project>
```

`Desktop.ApiClient.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>Desktop.ApiClient</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\Desktop.Models\Desktop.Models.csproj" />
    <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
    <Reference Include="System.Net.Http" />
  </ItemGroup>
</Project>
```

`Desktop.UI.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <RootNamespace>Desktop.UI</RootNamespace>
    <AssemblyName>MusicDLAccessible</AssemblyName>
    <UseWindowsForms>true</UseWindowsForms>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\Desktop.ApiClient\Desktop.ApiClient.csproj" />
    <ProjectReference Include="..\Desktop.Models\Desktop.Models.csproj" />
  </ItemGroup>
</Project>
```

Each test project uses:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" PrivateAssets="All" />
  </ItemGroup>
</Project>
```

Add the required project references to each test project.

- [ ] Step 4: Create `Program.cs`:

```csharp
using System;
using System.Windows.Forms;

namespace Desktop.UI
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Forms.MainForm());
        }
    }
}
```

Create temporary empty `MainForm`, API, model, and test files so the solution builds.

- [ ] Step 5: Generate the solution and verify:

```powershell
cd musicdl-accessible\desktop
dotnet build WindowsCore.sln -c Debug
```

Expected: build completes with zero errors.

- [ ] Step 6: Run baseline tests:

```powershell
dotnet test WindowsCore.sln -c Debug --no-build
```

Expected: zero tests fail; zero tests is acceptable only in this task.

- [ ] Step 7: Commit:

```bash
git add musicdl-accessible/desktop
git commit -m "feat(windows): scaffold net48 winforms client"
```

---

### Task 2: Implement engine contract models

**Files:**
- Modify: `src/Desktop.Models/EngineInfo.cs`
- Modify: `src/Desktop.Models/EngineSettings.cs`
- Modify: `src/Desktop.Models/SourceInfo.cs`
- Modify: `src/Desktop.Models/SearchModels.cs`
- Modify: `src/Desktop.Models/TaskModels.cs`
- Test: `tests/Desktop.Models.Tests/EngineModelTests.cs`
- Create: `tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj`

**Interfaces:**
- `EngineInfo`: `EngineVersion`, `ApiVersion`, `MusicdlVersion`, `Status`.
- `SourceInfo`: `Id`, `DisplayName`, `Enabled`, `RequiresCookie`, `Status`.
- `Song`: `SongId`, `Source`, `Title`, `Artists`, `Album`, `Ext`, `Quality`, `FileSizeBytes`, `DurationSeconds`, `Bitrate`, `CoverUrl`, `Downloadable`.
- `SearchRequest`: `Keyword`, `LimitPerSource`.
- `SearchResponse`: `Keyword`, `Results`, `Failures`.
- `DownloadTask`: `TaskId`, `SongId`, `Source`, `Title`, `Artists`, `Album`, `Status`, `Progress`, `DownloadedBytes`, `TotalBytes`, `SpeedBytesPerSecond`, `ErrorCode`, `ErrorMessage`, `CreatedAt`, `CompletedAt`, `FilePath`, `FileAvailable`.
- `DownloadRequest`: `SongId`.
- `TaskStatus`: queued, parsing, downloading, completed, failed, cancelled.

- [ ] Step 1: Add `Newtonsoft.Json` 13.0.3 to `Desktop.Models.csproj` and add the test project to the solution.

- [ ] Step 2: Write a failing serialization test:

```csharp
using Desktop.Models;
using Newtonsoft.Json;
using Xunit;

public sealed class EngineModelTests
{
    [Fact]
    public void Song_deserializes_snake_case_payload()
    {
        const string json = "{\"song_id\":\"abc\",\"source\":\"NeteaseMusicClient\",\"title\":\"Title\",\"artists\":[\"Artist\"],\"album\":\"Album\",\"ext\":\".mp3\",\"quality\":\"320kbps\",\"file_size_bytes\":123,\"duration_s\":180,\"downloadable\":true}";
        var song = JsonConvert.DeserializeObject<Song>(json);

        Assert.Equal("abc", song.SongId);
        Assert.Equal(123, song.FileSizeBytes);
        Assert.True(song.Downloadable);
    }

    [Fact]
    public void Search_response_deserializes_partial_failure()
    {
        const string json = "{\"keyword\":\"hello\",\"results\":{\"MiguMusicClient\":[]},\"failures\":[{\"source\":\"QQMusicClient\",\"code\":\"source_search_failed\",\"message\":\"blocked\"}]}";
        var response = JsonConvert.DeserializeObject<SearchResponse>(json);

        Assert.Equal("hello", response.Keyword);
        Assert.Equal("QQMusicClient", response.Failures[0].Source);
    }
}
```

- [ ] Step 3: Run and verify failure:

```powershell
dotnet test tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj
```

Expected: compile failure because model members do not exist.

- [ ] Step 4: Implement concrete public classes with get/set properties. Annotate each JSON-mapped property with `[JsonProperty("snake_case_name")]`. Use `string[]` for artists, `Dictionary<string, Song[]>` for search results, and `SourceFailure[]` for failures.

- [ ] Step 5: Run tests and expect two passes:

```powershell
dotnet test tests/Desktop.Models.Tests/Desktop.Models.Tests.csproj
```

- [ ] Step 6: Commit:

```bash
git add musicdl-accessible/desktop/src/Desktop.Models musicdl-accessible/desktop/tests/Desktop.Models.Tests musicdl-accessible/desktop/WindowsCore.sln
git commit -m "feat(windows): add engine contract models"
```

---

### Task 3: Implement health, sources, and API errors

**Files:**
- Create: `src/Desktop.ApiClient/IEngineClient.cs`
- Create: `src/Desktop.ApiClient/EngineApiException.cs`
- Create: `src/Desktop.ApiClient/EngineClient.cs`
- Test: `tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- Test: `tests/Desktop.ApiClient.Tests/FakeHttpHandler.cs`

**Interfaces:**
- `IEngineClient.HealthAsync(CancellationToken)` returns `EngineInfo`.
- `IEngineClient.SourcesAsync(CancellationToken)` returns `IReadOnlyList<SourceInfo>`.
- `EngineApiException` exposes `Code`, `Message`, `StatusCode`.
- Constructor: `EngineClient(string baseUrl, string token)`.

- [ ] Step 1: Write a fake handler and two failing tests. The fake handler records request headers and returns canned JSON.

```csharp
public sealed class FakeHttpHandler : HttpMessageHandler
{
    public HttpRequestMessage LastRequest { get; private set; }
    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return Task.FromResult(Responder(request));
    }
}
```

Test unauthorized-style error body:

```json
{"detail":{"code":"unauthorized","message":"Invalid engine token.","details":{}}}
```

Assert `EngineApiException.Code == "unauthorized"` and `StatusCode == 401`.

Test health/source JSON and assert `X-Engine-Token` was sent.

- [ ] Step 2: Run and verify compile failure because `EngineClient` is not implemented.

- [ ] Step 3: Implement `EngineClient`. Required behavior:
  - normalize base URL through `new Uri(new Uri(baseUrl), relativePath)`;
  - send `X-Engine-Token` on every request;
  - read JSON with `JsonConvert.DeserializeObject<T>`;
  - on non-success, parse `detail` and throw `EngineApiException`;
  - if parsing fails, use the HTTP status and response body as the message;
  - never include the token in `EngineApiException.Message`.

- [ ] Step 4: Run API tests and expect all pass.

```powershell
dotnet test tests/Desktop.ApiClient.Tests/Desktop.ApiClient.Tests.csproj
```

- [ ] Step 5: Commit:

```bash
git add musicdl-accessible/desktop/src/Desktop.ApiClient musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests musicdl-accessible/desktop/WindowsCore.sln
git commit -m "feat(windows): add authenticated engine api client"
```

---

### Task 4: Implement search API

**Files:**
- Modify: `src/Desktop.ApiClient/IEngineClient.cs`
- Modify: `src/Desktop.ApiClient/EngineClient.cs`
- Modify: `tests/Desktop.ApiClient.Tests/EngineClientTests.cs`

**Interfaces:**
- `Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken)`.
- HTTP request: `POST /search`.
- JSON body uses `keyword` and `limit_per_source`.

- [ ] Step 1: Write failing test with canned engine response containing one Migu song and one QQ failure.

Assert:
- method is POST;
- absolute URI ends with `/search`;
- request JSON contains `"keyword":"hello"`;
- response song maps to `Song.SongId`;
- failure remains in `SearchResponse.Failures`.

- [ ] Step 2: Run and verify the new test fails.

- [ ] Step 3: Implement `SearchAsync`.

- [ ] Step 4: Run all API tests:

```powershell
dotnet test tests/Desktop.ApiClient.Tests/Desktop.ApiClient.Tests.csproj
```

- [ ] Step 5: Commit:

```bash
git add musicdl-accessible/desktop/src/Desktop.ApiClient musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests
git commit -m "feat(windows): add engine search api"
```

---

### Task 5: Implement download lifecycle API

**Files:**
- Modify: `src/Desktop.ApiClient/IEngineClient.cs`
- Modify: `src/Desktop.ApiClient/EngineClient.cs`
- Modify: `tests/Desktop.ApiClient.Tests/EngineClientTests.cs`

**Interfaces:**
- `Task<DownloadTask> CreateDownloadAsync(string songId, CancellationToken cancellationToken)`.
- `Task<IReadOnlyList<DownloadTask>> ListTasksAsync(CancellationToken)`.
- `Task<DownloadTask> GetTaskAsync(string taskId, CancellationToken)`.
- `Task<DownloadTask> CancelAsync(string taskId, CancellationToken)`.
- `Task<DownloadTask> RetryAsync(string taskId, CancellationToken)`.

HTTP routes:
- `POST /downloads`;
- `GET /downloads`;
- `GET /downloads/{taskId}`;
- `POST /downloads/{taskId}/cancel`;
- `POST /downloads/{taskId}/retry`.

- [ ] Step 1: Write failing tests for all five methods. URLs must be URI-escaped. `CreateDownloadAsync` sends `{"song_id":"abc"}`. Cancellation returns `download.cancelled`; retry returns `download.started`.

- [ ] Step 2: Run tests and verify failure.

- [ ] Step 3: Implement methods with `POST` / `GET` as listed.

- [ ] Step 4: Run API suite and expect all pass.

- [ ] Step 5: Commit:

```bash
git add musicdl-accessible/desktop/src/Desktop.ApiClient musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests
git commit -m "feat(windows): add download lifecycle api"
```

---

### Task 6: Define the testable main-view contract and presenter

**Files:**
- Create: `src/Desktop.UI/Presentation/IMainView.cs`
- Create: `src/Desktop.UI/Presentation/MainPresenter.cs`
- Test: `tests/Desktop.Presentation.Tests/FakeEngineClient.cs`
- Test: `tests/Desktop.Presentation.Tests/FakeMainView.cs`
- Test: `tests/Desktop.Presentation.Tests/MainPresenterTests.cs`

**Interfaces:**

```csharp
public interface IMainView
{
    event EventHandler SearchRequested;
    event EventHandler AddSelectedRequested;
    event EventHandler RefreshQueueRequested;
    event EventHandler CancelRequested;
    event EventHandler RetryRequested;

    string Keyword { get; set; }
    string StatusText { set; }
    string ErrorText { set; }
    bool IsBusy { set; }
    bool QueueVisible { get; }

    void SetSources(IReadOnlyList<SourceInfo> sources);
    void SetSearchResults(IReadOnlyList<Song> songs);
    void SetTasks(IReadOnlyList<DownloadTask> tasks);

    IReadOnlyList<string> GetSelectedSourceIds();
    IReadOnlyList<string> GetSelectedSongIds();
    string GetSelectedTaskId();
}
```

Presenter constructor:

```csharp
public MainPresenter(IEngineClient engineClient, IMainView view)
```

Public methods:

```csharp
Task InitializeAsync();
Task SearchAsync();
Task AddSelectedAsync();
Task RefreshQueueAsync();
Task CancelSelectedAsync();
Task RetrySelectedAsync();
```

- [ ] Step 1: Write fake classes and failing presenter tests:
  - initialization loads health and all enabled sources;
  - search sends explicitly selected source IDs and replaces results;
  - when no source is selected, search uses all enabled IDs returned by `SourcesAsync`;
  - search failure sets visible `ErrorText` and keeps prior results;
  - one source failing does not prevent successful source results from being shown;
  - add selected creates one task per selected song and refreshes queue;
  - cancel calls cancel for selected task;
  - retry calls retry for selected task;
  - no selected song causes a visible validation message but no HTTP call;
  - no selected task causes a visible validation message but no HTTP call;
  - busy state prevents concurrent search and add operations.

- [ ] Step 2: Run tests and verify failure.

- [ ] Step 3: Implement presenter. Required behavior:
  - wrap each operation in try/catch;
  - catch `EngineApiException` and display `Code + ": " + Message`;
  - catch unexpected exceptions and display a stable message plus exception type;
  - set `IsBusy = true` before network calls and `false` in finally;
  - preserve previous search results after a failed search;
  - after successful search, replace results and set status `Search complete`;
  - after adding tasks, clear result selection through the new task refresh;
  - do not automatically retry failed downloads;
  - never write token or full HTTP headers to error text.

- [ ] Step 4: Run presentation tests:

```powershell
dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj
```

Expected: all tests pass.

- [ ] Step 5: Commit:

```bash
git add musicdl-accessible/desktop/src/Desktop.UI/Presentation musicdl-accessible/desktop/tests/Desktop.Presentation.Tests
git commit -m "feat(windows): add testable main workflow presenter"
```

---

### Task 7: Implement the accessible WinForms main form

**Files:**
- Modify: `src/Desktop.UI/Forms/MainForm.cs`
- Modify: `src/Desktop.UI/Program.cs`
- Create: `src/Desktop.UI/Settings/AppSettingsStore.cs`
- Test: add presenter integration smoke test or use existing presentation tests.

**UI contract:**

Main controls in stable Tab order:
1. Base URL `TextBox`, accessible name `引擎地址`;
2. Token `TextBox`, `UseSystemPasswordChar = true`, accessible name `访问令牌`;
3. `Button`, accessible name `连接测试`;
4. Keyword `TextBox`, accessible name `关键词`;
5. Sources `CheckedListBox`, accessible name `音源`;
6. `Button`, accessible name `搜索`;
7. Search results `ListView`, accessible name `搜索结果`;
8. `Button`, accessible name `添加到下载队列`;
9. Queue `ListView`, accessible name `下载队列`;
10. `Button`, accessible name `取消任务`;
11. `Button`, accessible name `重试任务`;
12. `Button`, accessible name `刷新队列`;
13. status `Label`, accessible name `状态`.

Main menu:
- `MainMenu` named `主菜单`;
- `文件 > 退出`: `Alt+F4` handled conventionally;
- `视图 > 搜索`, `视图 > 下载队列`;
- `帮助 > 键盘说明`.

ListView columns:
- Search results: 标题, 歌手, 专辑, 音源, 音质, 时长;
- Queue: 标题, 音源, 状态, 进度, 已下载, 失败原因.

Required behavior:
- `Form.Font = SystemFonts.MessageBoxFont`;
- `AutoScaleMode = AutoScaleMode.Dpi`;
- token control masks input and `AccessibleDescription` only says `用于引擎身份验证，不会完整显示`;
- results and queue are `View = View.Details`, `FullRowSelect = true`, `MultiSelect = true`, `HideSelection = false`;
- queue results use stable `ListViewItem.Name = TaskId` and `Tag = DownloadTask`;
- search result items use `Tag = Song`;
- selecting an item must not call the engine;
- `Enter` on search results only changes selection; add-to-queue uses button or `Ctrl+D`;
- timer polling never calls `Select()`, `Focus()`, or changes `ActiveControl`;
- status text changes update `Label.Text`; if `RaiseAutomationNotification` is available, announce as `ImportantMostRecent`, otherwise visible text remains the fallback.

- [ ] Step 1: Implement `AppSettingsStore` using `%APPDATA%\MusicDLAccessible\settings.json`. Settings fields: `BaseUrl`, `Token`, `SelectedSourceIds`, `WindowWidth`, `WindowHeight`. Never log token. Use `JsonConvert` with `NullValueHandling.Ignore`.

- [ ] Step 2: Implement `MainForm` and wire events to `MainPresenter`.

- [ ] Step 3: Verify build:

```powershell
dotnet build WindowsCore.sln -c Debug
```

Expected: zero errors.

- [ ] Step 4: Commit:

```bash
git add musicdl-accessible/desktop/src/Desktop.UI
git commit -m "feat(windows): add accessible winforms main form"
```

---

### Task 8: Implement queue polling and progress rendering

**Files:**
- Modify: `src/Desktop.UI/Forms/MainForm.cs`
- Modify: `src/Desktop.UI/Presentation/MainPresenter.cs`
- Modify: `src/Desktop.UI/Presentation/IMainView.cs`
- Modify: `tests/Desktop.Presentation.Tests/FakeMainView.cs`
- Modify: `tests/Desktop.Presentation.Tests/MainPresenterTests.cs`

**Interfaces:**
- Add `PollTickAsync()` to `MainPresenter`.
- Add `QueueVisible` to `IMainView`.
- UI uses `System.Windows.Forms.Timer` with `Interval = 1000`.

- [ ] Step 1: Write failing tests:
  - a poll updates task list and progress text;
  - polling when `QueueVisible=false` does not call the engine;
  - a polling failure updates error text but does not clear task list;
  - polling does not change view busy state or focus.

- [ ] Step 2: Implement polling. Only one poll may run at a time. Use a presenter-side `Interlocked` flag or async lock. Render progress as text, for example:

```text
45% | 12.3 MB / 27.1 MB | 2.1 MB/s
```

If values are unavailable, display `进度未知`, not an empty cell.

- [ ] Step 3: Start the timer after successful initial source load; stop it during form close.

- [ ] Step 4: Run all tests:

```powershell
dotnet test WindowsCore.sln -c Debug
```

Expected: all tests pass.

- [ ] Step 5: Commit:

```bash
git add musicdl-accessible/desktop
git commit -m "feat(windows): add accessible queue polling"
```

---

### Task 9: Implement explicit keyboard and menu workflow

**Files:**
- Modify: `src/Desktop.UI/Forms/MainForm.cs`
- Create: `docs/musicdl-accessible/windows-keyboard-accessibility.md`

**Shortcut map:**

| Action | Shortcut |
|---|---|
| Focus keyword | `Ctrl+L` |
| Search | `Ctrl+Enter` |
| Add selected to queue | `Ctrl+D` |
| Refresh queue | `F5` |
| Cancel selected task | `Ctrl+Delete` |
| Retry selected task | `Ctrl+R` |
| Main menu | `Alt` or `F10` |

- [ ] Step 1: Implement shortcuts through `ToolStripMenuItem.ShortcutKeys` where possible and `ProcessCmdKey` only for control-level keys not representable by menu items.

- [ ] Step 2: Set explicit `TabIndex` values in the order listed in Task 7. Set `TabStop=false` on layout panels, group boxes, labels, and status text.

- [ ] Step 3: Implement connection test:
  - reads base URL and token;
  - calls health;
  - on success shows `连接成功`;
  - on failure shows readable engine error;
  - saves settings only after a successful health check.

- [ ] Step 4: Write keyboard accessibility documentation with the exact shortcut table and NVDA verification flow.

- [ ] Step 5: Build and test:

```powershell
dotnet build WindowsCore.sln -c Debug
dotnet test WindowsCore.sln -c Debug
```

- [ ] Step 6: Commit:

```bash
git add musicdl-accessible/desktop docs/musicdl-accessible/windows-keyboard-accessibility.md
git commit -m "feat(windows): add keyboard menu workflow"
```

---

### Task 10: Manual NVDA verification and release readiness

**Files:**
- Create: `docs/musicdl-accessible/windows-core-mvp-audit.md`
- Create: `musicdl-accessible/desktop/run-engine-and-ui.ps1`

**Manual setup:**

```powershell
cd musicdl-accessible\engine
$env:ENGINE_TOKEN='local-only-token'
D:\000\codex\.worktrees\musicdl-engine-mvp\.venv\Scripts\python.exe -m uvicorn engine.app:create_app --factory --host 127.0.0.1 --port 8765
```

If the engine worktree was removed after merge, recreate a local virtual environment from `musicdl-accessible/engine/requirements-local.txt` or use the existing Python environment with `musicdl==2.14.0`.

- [ ] Step 1: Create `run-engine-and-ui.ps1`. Script must:
  - require `ENGINE_TOKEN`;
  - start Uvicorn from `musicdl-accessible/engine`;
  - start the WinForms EXE;
  - provide comments for stopping both processes;
  - not echo the token.

- [ ] Step 2: Start the engine and Windows app.

- [ ] Step 3: With NVDA running, verify each item audibly:
  - open app and read main controls;
  - enter base URL and token;
  - connection test succeeds;
  - focus keyword and search;
  - read all search columns for at least one result;
  - select one result, then add it to queue;
  - select a second result and batch add;
  - read queue status and progress text;
  - cancel one queued or downloading task;
  - retry one failed task;
  - receive a visible and NVDA-perceivable failure when the engine is stopped;
  - close dialogs and return focus predictably.

- [ ] Step 4: Verify keyboard-only behavior:
  - complete the full workflow without mouse;
  - `Alt`, `F10`, arrow keys, `Enter`, `Esc`, `Tab`, and `Shift+Tab` behave predictably;
  - focus never triggers network work;
  - polling does not steal focus;
  - status and errors are readable;
  - high contrast and 125% / 150% scaling remain usable.

- [ ] Step 5: Record audit results in `windows-core-mvp-audit.md` using pass/fail and exact reproduction steps. Any blocker must be fixed before claiming Windows Core MVP complete.

- [ ] Step 6: Final verification:

```powershell
dotnet build WindowsCore.sln -c Debug
dotnet test WindowsCore.sln -c Debug --no-build
```

Expected: build succeeds and all tests pass.

- [ ] Step 7: Commit:

```bash
git add musicdl-accessible/desktop docs/musicdl-accessible
git commit -m "docs(windows): complete nvda core audit"
```

---

## Definition of Done

- [ ] `dotnet build WindowsCore.sln -c Debug` succeeds.
- [ ] `dotnet test WindowsCore.sln -c Debug` passes with zero failures.
- [ ] App starts with .NET Framework 4.8 WinForms.
- [ ] Health, sources, search, add download, queue, cancel, retry, and polling work against Engine MVP.
- [ ] No network work is triggered by focus movement, list selection, or polling.
- [ ] Token is masked and not logged.
- [ ] NVDA can complete the entire core workflow.
- [ ] Keyboard-only workflow passes without mouse.
- [ ] High contrast and DPI scaling checks pass.
- [ ] Manual NVDA audit is recorded with no open blockers.


