# musicdl Accessible Windows Client Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build and verify a Windows-only, keyboard-first, NVDA/Narrator-accessible musicdl client with an app-managed local Python engine.

**Architecture:** Restore the proven net48 WinForms and FastAPI MVP from commit `5962b71`, then harden it into a portable application. The .NET app owns settings, token generation, Python 3.13 environment preparation, engine process lifetime, upstream version checking, focus, and screen-reader announcements. The Python engine remains the only component that imports `musicdl`.

**Tech Stack:** .NET Framework 4.8, C# 7.3, WinForms, HttpClient, Newtonsoft.Json 13, xUnit 2; Python 3.13, FastAPI, Uvicorn, Pydantic v2, pytest; pinned `musicdl==2.14.0`.

## Global Constraints

- Target framework is exactly `net48`; language version is `C# 7.3`.
- UI uses standard WinForms controls; do not use WPF, WebView, MAUI, Electron, or owner-drawn lists.
- Python engine uses Python 3.13 and pins `musicdl==2.14.0`.
- Engine binds only to `127.0.0.1`; default endpoint is `http://127.0.0.1:8765`.
- Every protected request sends `X-Engine-Token`; token is masked and never logged in full.
- All UI-facing JSON keys are snake_case.
- A source failure cannot fail the whole search; a task failure cannot fail the queue.
- Explicit activation only: focus changes, list selection, polling, and timers never start network work.
- Every actionable control has a concise `AccessibleName`; labels, panels, group boxes, and status text are not Tab stops.
- This is personal, noncommercial software and must not be publicly redistributed.
- No Android, iOS, public installer, auto-upgrade, Cookie editor, proxy editor, lyrics editor, or playback is in scope.
- Manual NVDA/Narrator checks remain PENDING until performed; do not claim PASS without evidence.

## File Structure

```text
musicdl-accessible/engine/
  engine/
    app.py
    upstream.py
  scripts/
    prepare_engine.py
  tests/
    test_app_runtime.py
    test_upstream_api.py
    test_prepare_engine.py
musicdl-accessible/desktop/
  global.json
  Directory.Build.props
  WindowsCore.sln
  run-engine-and-ui.ps1
  src/Desktop.Models/
  src/Desktop.ApiClient/
  src/Desktop.Presentation/
  src/Desktop.UI/
  tests/
docs/musicdl-accessible/
  windows-core-mvp-audit.md
```

The first task intentionally restores a complete, previously tested implementation from Git history. Later tasks adapt it to the confirmed Windows-only portable design rather than rebuilding every model and form from scratch.

---

### Task 1: Restore and verify the Windows/engine MVP baseline

**Files:**
- Restore all paths under `musicdl-accessible/engine` and `musicdl-accessible/desktop` from Git commit `5962b71045120e0968647ba95f0221068ac63598`.
- Do not restore deleted Android design content or unrelated legacy docs.

**Interfaces:**
- Produces Python package `engine`, FastAPI factory `engine.app.create_app`, and net48 solution `WindowsCore.sln`.
- Produces the baseline classes `EngineClient`, `MainPresenter`, `MainForm`, and `AppSettingsStore` used by later tasks.

- [ ] **Step 1: Restore the known-good implementation**

```powershell
git checkout 5962b71045120e0968647ba95f0221068ac63598 -- musicdl-accessible/engine musicdl-accessible/desktop
git status --short
```

Expected: only restored engine and desktop paths appear in status.

- [ ] **Step 2: Create the Python 3.13 virtual environment**

```powershell
$python = Join-Path $env:LOCALAPPDATA 'Programs\Python\Python313\python.exe'
& $python -m venv musicdl-accessible\engine\.venv
musicdl-accessible\engine\.venv\Scripts\python.exe -m pip install --disable-pip-version-check --upgrade pip
musicdl-accessible\engine\.venv\Scripts\python.exe -m pip install --disable-pip-version-check -r musicdl-accessible\engine\requirements-local.txt -e musicdl-accessible\engine[test]
```

Expected: pip exits zero and `musicdl`, FastAPI, Uvicorn, and pytest are importable in the venv.

- [ ] **Step 3: Run engine tests**

```powershell
cd musicdl-accessible\engine
.\.venv\Scripts\python.exe -m pytest -q
cd ..\..
```

Expected: all restored engine tests pass with zero failures.

- [ ] **Step 4: Run .NET build and tests**

```powershell
cd musicdl-accessible\desktop
dotnet build WindowsCore.sln -c Debug
dotnet test WindowsCore.sln -c Debug --no-build
cd ..\..
```

Expected: both commands exit zero.

- [ ] **Step 5: Commit the restored baseline**

```powershell
git add musicdl-accessible/engine musicdl-accessible/desktop
git commit -m "feat(windows): restore accessible client and engine baseline"
```

---

### Task 2: Bind engine download root and expose upstream check API

**Files:**
- Modify: `musicdl-accessible/engine/engine/app.py`
- Create: `musicdl-accessible/engine/engine/upstream.py`
- Create: `musicdl-accessible/engine/tests/test_app_runtime.py`
- Create: `musicdl-accessible/engine/tests/test_upstream_api.py`

**Interfaces:**
- Consumes restored `create_app(adapter=None, token=None, download_dir=None) -> FastAPI`.
- Produces environment variable `ENGINE_DOWNLOAD_DIR`, used only when the `download_dir` argument is absent.
- Produces `engine.upstream.read_lock(path: Path) -> dict[str, str]`.
- Produces `engine.upstream.latest_release(project: str) -> dict[str, object]`.
- Produces protected `GET /upstream/check`.

- [ ] **Step 1: Write failing runtime and upstream tests**

Create `tests/test_app_runtime.py`:

```python
from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

AUTH = {"X-Engine-Token": "test-token"}


def test_environment_download_root_is_used(monkeypatch, tmp_path):
    monkeypatch.setenv("ENGINE_DOWNLOAD_DIR", str(tmp_path / "music"))
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/settings", headers=AUTH)

    assert response.status_code == 200
    assert response.json()["download_dir"] == str(tmp_path / "music")
```

Create `tests/test_upstream_api.py`:

```python
from fastapi.testclient import TestClient

import engine.app as app_module
from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

AUTH = {"X-Engine-Token": "test-token"}


def test_upstream_check_reports_update_availability(monkeypatch):
    monkeypatch.setattr(
        app_module,
        "read_lock",
        lambda path: {
            "project": "CharlesPikachu/musicdl",
            "stable_version": "2.14.0",
            "stable_source_tag": "v2.14.0",
        },
    )
    monkeypatch.setattr(
        app_module,
        "latest_release",
        lambda project: {"tag_name": "v2.15.0", "version": "2.15.0"},
    )
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/upstream/check", headers=AUTH)

    assert response.status_code == 200
    body = response.json()
    assert body["current_version"] == "2.14.0"
    assert body["latest_version"] == "2.15.0"
    assert body["update_available"] is True
```

- [ ] **Step 2: Run the new tests and verify failure**

```powershell
cd musicdl-accessible\engine
.\.venv\Scripts\python.exe -m pytest tests/test_app_runtime.py tests/test_upstream_api.py -q
cd ..\..
```

Expected: FAIL because `ENGINE_DOWNLOAD_DIR` is ignored and `/upstream/check` does not exist.

- [ ] **Step 3: Implement upstream helper**

Create `engine/upstream.py`:

```python
import json
from pathlib import Path
from typing import Any, Dict

import httpx

LOCK_PATH = Path(__file__).resolve().parents[1] / "UPSTREAM.md"


def read_lock(path: Path) -> Dict[str, str]:
    lock: Dict[str, str] = {}
    for raw_line in path.read_text(encoding="utf-8").splitlines():
        line = raw_line.strip()
        if line.startswith("- ") and ":" in line:
            name, value = line[2:].split(":", 1)
            lock[name.strip()] = value.strip()
    return lock


def latest_release(project: str) -> Dict[str, Any]:
    response = httpx.get(
        f"https://api.github.com/repos/{project}/releases/latest",
        timeout=15,
        headers={"Accept": "application/vnd.github+json"},
    )
    response.raise_for_status()
    payload = response.json()
    tag = str(payload.get("tag_name", ""))
    return {
        "tag_name": tag,
        "version": tag[1:] if tag.startswith("v") else tag,
        "html_url": payload.get("html_url", ""),
    }
```

- [ ] **Step 4: Wire runtime settings and API endpoint**

At the top of `engine/app.py`, add:

```python
from . import upstream as upstream_module
from .upstream import latest_release, read_lock
```

Change the download-root line inside `create_app` to:

```python
download_dir = download_dir or os.getenv("ENGINE_DOWNLOAD_DIR") or Path("downloads")
root_download_dir = Path(download_dir)
```

Inside `create_app`, after the authenticated dependency is defined, add:

```python
@app.get("/upstream/check")
def upstream_check(_: None = Depends(authorized)) -> dict:
    lock = upstream_module.read_lock(upstream_module.LOCK_PATH)
    current_version = lock.get("stable_version", "")
    project = lock.get("project", "CharlesPikachu/musicdl")
    try:
        release = upstream_module.latest_release(project)
        latest_version = str(release.get("version", ""))
        error = None
    except Exception as exception:
        release = {}
        latest_version = ""
        error = f"Unable to reach GitHub: {exception}"

    return {
        "project": project,
        "current_version": current_version,
        "latest_version": latest_version,
        "update_available": bool(latest_version and latest_version != current_version),
        "release_url": release.get("html_url", ""),
        "error": error,
    }
```

- [ ] **Step 5: Run engine tests**

```powershell
cd musicdl-accessible\engine
.\.venv\Scripts\python.exe -m pytest -q
cd ..\..
```

Expected: all tests pass, including restored tests.

- [ ] **Step 6: Commit**

```powershell
git add musicdl-accessible/engine/engine/app.py musicdl-accessible/engine/engine/upstream.py musicdl-accessible/engine/tests/test_app_runtime.py musicdl-accessible/engine/tests/test_upstream_api.py
git commit -m "feat(engine): add portable download root and upstream check api"
```

---
### Task 3: Add accessible Python environment preparation

**Files:**
- Create: `musicdl-accessible/engine/scripts/__init__.py`
- Create: `musicdl-accessible/engine/scripts/prepare_engine.py`
- Create: `musicdl-accessible/engine/tests/test_prepare_engine.py`

**Interfaces:**
- Produces `python -m scripts.prepare_engine --base-python <path> --engine-root <path>`.
- Emits reviewable lines in the form `stage|message`.
- Returns exit code 0 after venv creation and dependency installation.

- [ ] **Step 1: Write failing preparation tests**

Create `tests/test_prepare_engine.py`:

```python
from scripts.prepare_engine import build_install_command, build_venv_command


def test_venv_command_uses_requested_base_python():
    command = build_venv_command("py313.exe", "engine-root")
    assert command == ["py313.exe", "-m", "venv", "engine-root\\.venv"]


def test_install_command_pins_local_sources():
    command = build_install_command("engine-root\\.venv\\Scripts\\python.exe", "engine-root")
    assert command[:4] == ["engine-root\\.venv\\Scripts\\python.exe", "-m", "pip", "install"]
    assert "--disable-pip-version-check" in command
    assert command[-2:] == ["-r", "engine-root\\requirements-local.txt"]
```

- [ ] **Step 2: Run and verify failure**

```powershell
cd musicdl-accessible\engine
.\.venv\Scripts\python.exe -m pytest tests/test_prepare_engine.py -q
cd ..\..
```

Expected: FAIL with `ModuleNotFoundError: No module named 'scripts'`.

- [ ] **Step 3: Implement preparation command**

Create `scripts/__init__.py`:

```python
"""Engine preparation helpers."""
```

Create `scripts/prepare_engine.py`:

```python
import argparse
import subprocess
from pathlib import Path


def build_venv_command(base_python: str, engine_root: str) -> list[str]:
    return [base_python, "-m", "venv", str(Path(engine_root) / ".venv")]


def build_install_command(venv_python: str, engine_root: str) -> list[str]:
    return [
        venv_python,
        "-m",
        "pip",
        "install",
        "--disable-pip-version-check",
        "-r",
        str(Path(engine_root) / "requirements-local.txt"),
        "-e",
        str(Path(engine_root) / "."),
    ]


def report(stage: str, message: str) -> None:
    print(f"{stage}|{message}", flush=True)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-python", required=True)
    parser.add_argument("--engine-root", required=True)
    arguments = parser.parse_args()
    engine_root = Path(arguments.engine_root).resolve()
    venv_python = engine_root / ".venv" / "Scripts" / "python.exe"

    try:
        report("python", "Checking Python 3.13...")
        version = subprocess.run(
            [arguments.base_python, "-c", "import sys; print(sys.version_info[:2])"],
            check=True,
            capture_output=True,
            text=True,
        ).stdout.strip()
        if "(3, 13)" not in version:
            raise RuntimeError(f"Python 3.13 is required, found {version}.")

        if venv_python.exists():
            report("venv", "Checking the existing local engine environment...")
            probe = subprocess.run(
                [str(venv_python), "-c", "import uvicorn, musicdl"],
                capture_output=True,
                text=True,
            )
            if probe.returncode == 0:
                report("ready", "The engine environment is ready.")
                return 0

        report("venv", "Creating the local engine environment...")
        subprocess.run(build_venv_command(arguments.base_python, str(engine_root)), check=True)

        report("install", "Installing the locked musicdl engine dependencies...")
        subprocess.run(
            build_install_command(str(venv_python), str(engine_root)),
            check=True,
        )
    except Exception as exception:
        report("error", str(exception))
        return 1

    report("ready", "The engine environment is ready.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
```

- [ ] **Step 4: Run preparation tests and real preparation**

```powershell
cd musicdl-accessible\engine
.\.venv\Scripts\python.exe -m pytest tests/test_prepare_engine.py -q
.\.venv\Scripts\python.exe -m scripts.prepare_engine --base-python "$env:LOCALAPPDATA\Programs\Python\Python313\python.exe" --engine-root .
cd ..\..
```

Expected: tests pass and real preparation exits 0 after printing `ready|The engine environment is ready.`.

- [ ] **Step 5: Commit**

```powershell
git add musicdl-accessible/engine/scripts musicdl-accessible/engine/tests/test_prepare_engine.py
git commit -m "feat(engine): add accessible portable environment preparation"
```

---

### Task 4: Generate portable settings safely

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Settings/AppSettingsStore.cs`
- Create: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/AppSettingsStoreTests.cs`

**Interfaces:**
- Extends `AppSettings` with `string DownloadDirectory` and `int LimitPerSource`.
- `AppSettingsStore.Load()` returns a nonempty cryptographic token when settings do not already contain one.
- `Normalize` defaults `DownloadDirectory` to `%USERPROFILE%\Music\MusicDLAccessible`.

- [ ] **Step 1: Write failing settings tests**

Create `tests/Desktop.Presentation.Tests/AppSettingsStoreTests.cs`:

```csharp
using System;
using System.IO;
using Desktop.UI.Settings;
using Xunit;

public sealed class AppSettingsStoreTests
{
    [Fact]
    public void Load_GeneratesTokenAndDownloadDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        AppSettings settings = new AppSettingsStore(path).Load();

        Assert.False(string.IsNullOrWhiteSpace(settings.Token));
        Assert.Equal(5, settings.LimitPerSource);
        Assert.EndsWith(
            Path.Combine("Music", "MusicDLAccessible"),
            settings.DownloadDirectory,
            StringComparison.OrdinalIgnoreCase);
    }


    [Fact]
    public void Save_KeepsGeneratedTokenAndDownloadDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        AppSettingsStore store = new AppSettingsStore(path);
        AppSettings settings = store.Load();

        store.Save(settings);
        AppSettings loaded = store.Load();

        Assert.Equal(settings.Token, loaded.Token);
        Assert.Equal(settings.DownloadDirectory, loaded.DownloadDirectory);
        Assert.Equal(settings.LimitPerSource, loaded.LimitPerSource);
    }
}
```

- [ ] **Step 2: Run and verify failure**

```powershell
cd musicdl-accessible\desktop
dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj -c Debug
cd ..\..
```

Expected: compile FAIL because `DownloadDirectory` does not exist.

- [ ] **Step 3: Implement settings fields**

Add using directive to `AppSettingsStore.cs`:

```csharp
using System.Security.Cryptography;
```

Add property to `AppSettings` and initialize it in the constructor:

```csharp
public string DownloadDirectory { get; set; }
public int LimitPerSource { get; set; }
```

```csharp
DownloadDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    "Music",
    "MusicDLAccessible");
LimitPerSource = 5;
```

In `Normalize`, replace the empty-token branch with:

```csharp
if (string.IsNullOrWhiteSpace(result.Token))
{
    byte[] bytes = new byte[32];
    using (RandomNumberGenerator generator = RandomNumberGenerator.Create())
    {
        generator.GetBytes(bytes);
    }

    result.Token = Convert.ToBase64String(bytes)
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');
}
```

Add after it:

```csharp
if (result.LimitPerSource < 1 || result.LimitPerSource > 20)
{
    result.LimitPerSource = 5;
}

if (string.IsNullOrWhiteSpace(result.DownloadDirectory))
{
    result.DownloadDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Music",
        "MusicDLAccessible");
}
```

- [ ] **Step 4: Run settings tests**

```powershell
cd musicdl-accessible\desktop
dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj -c Debug
cd ..\..
```

Expected: all settings and presentation tests pass.

- [ ] **Step 5: Commit**

```powershell
git add musicdl-accessible/desktop/src/Desktop.UI/Settings/AppSettingsStore.cs musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/AppSettingsStoreTests.cs
git commit -m "feat(windows): generate portable settings and engine token"
```

---
### Task 5: Start and stop the engine from the Windows app

**Files:**
- Create: `musicdl-accessible/desktop/src/Desktop.UI/EngineRuntime/IProcessRunner.cs`
- Create: `musicdl-accessible/desktop/src/Desktop.UI/EngineRuntime/EngineProcessHost.cs`
- Create: `musicdl-accessible/desktop/src/Desktop.UI/Forms/StartupForm.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Program.cs`
- Create: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/EngineProcessHostTests.cs`

**Interfaces:**
- Produces `EngineProcessHost(AppSettings settings)`.
- Produces `void Prepare(Action<string> report)` and `void StartOwned(Action<string> report)`.
- Produces `void StopOwnedProcess()`.
- Produces modal `StartupForm(EngineProcessHost host)` returning `DialogResult.OK` only after engine startup returns successfully.

- [ ] **Step 1: Write failing process-command tests**

Create `EngineProcessHostTests.cs`:

```csharp
using System;
using System.Collections.Generic;
using System;
using System.Diagnostics;
using Desktop.UI.EngineRuntime;
using Desktop.UI.Settings;
using Xunit;

public sealed class EngineProcessHostTests
{
    private sealed class FakeHandle : IEngineProcessHandle
    {
        public bool HasExited { get; private set; }

        public void Kill(bool entireProcessTree)
        {
            HasExited = true;
        }
    }


    private sealed class RecordingRunner : IProcessRunner
    {
        public List<ProcessStartInfo> Started { get; } = new List<ProcessStartInfo>();

        public void Run(ProcessStartInfo startInfo, Action<string> report)
        {
            Started.Add(startInfo);
        }


        public IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report)
        {
            Started.Add(startInfo);
            return new FakeHandle();
        }
    }


    [Fact]
    public void Prepare_RunsPortablePythonPreparation()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings();
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        host.Prepare(message => { });

        Assert.EndsWith("python.exe", runner.Started[0].FileName, StringComparison.Ordinal);
        Assert.Contains("scripts.prepare_engine", runner.Started[0].Arguments);
    }


    [Fact]
    public void StartOwned_PassesTokenThroughEnvironmentNotArguments()
    {
        RecordingRunner runner = new RecordingRunner();
        AppSettings settings = new AppSettings { Token = "secret-token" };
        EngineProcessHost host = new EngineProcessHost(settings, runner);

        host.StartOwned(message => { });

        Assert.DoesNotContain("secret-token", runner.Started[1].Arguments);
        Assert.Equal("secret-token", runner.Started[1].EnvironmentVariables["ENGINE_TOKEN"]);
    }
}
```

- [ ] **Step 2: Run and verify compile failure**

```powershell
cd musicdl-accessible\desktop
dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj -c Debug
cd ..\..
```

Expected: compile FAIL because the runtime types do not exist.

- [ ] **Step 3: Implement process host**

Create `IProcessRunner.cs`:

```csharp
using System;
using System.Diagnostics;

namespace Desktop.UI.EngineRuntime
{
    public interface IEngineProcessHandle
    {
        bool HasExited { get; }

        void Kill(bool entireProcessTree);
    }


    public interface IProcessRunner
    {
        void Run(ProcessStartInfo startInfo, Action<string> report);

        IEngineProcessHandle Start(ProcessStartInfo startInfo, Action<string> report);
    }
}
```

Create `EngineProcessHost.cs` with three public methods. Store `_ownedProcess` without nullable annotation. The core commands are:

```csharp
prepare.Arguments = $"-m scripts.prepare_engine --base-python \"{basePython}\" --engine-root \"{engineRoot}\"";
start.Arguments = "-m uvicorn \"engine.app:create_app\" --factory --host 127.0.0.1 --port 8765";
start.EnvironmentVariables["ENGINE_TOKEN"] = _settings.Token;
start.EnvironmentVariables["ENGINE_DOWNLOAD_DIR"] = _settings.DownloadDirectory;
```

`Prepare` must use `%LOCALAPPDATA%\Programs\Python\Python313\python.exe`, run `scripts.prepare_engine`, redirect output to the report callback, and throw on nonzero exit. Compute `engineRoot` by combining `AppDomain.CurrentDomain.BaseDirectory` with six `..` segments followed by `engine`, so the default works from `src\Desktop.UI\bin\Debug\net48`.

At the end of `StartOwned`, before reporting readiness, wait for health with `HttpWebRequest`:

```csharp
bool ready = false;
for (int attempt = 0; attempt < 60 && !ready; attempt++)
{
    if (_ownedProcess.HasExited)
    {
        throw new InvalidOperationException("The engine exited during startup.");
    }

    try
    {
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(
            _settings.BaseUrl.TrimEnd('/') + "/health");
        request.Headers["X-Engine-Token"] = _settings.Token;
        request.Timeout = 2000;
        using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
        {
            ready = response.StatusCode == HttpStatusCode.OK;
        }
    }
    catch (WebException)
    {
        System.Threading.Thread.Sleep(500);
    }
}

if (!ready)
{
    throw new InvalidOperationException("The engine did not become healthy within 30 seconds.");
}
```

Add `using System.Net;` to the host. Do not put the token in query string or process arguments. `StartOwned` must use `.venv\Scripts\python.exe`, set the token only in environment, remember the returned `IEngineProcessHandle`, and report `本地引擎已启动。`. `StopOwnedProcess` must call `Kill(true)` only for a process this host started and swallow only cleanup exceptions into `Debug.WriteLine`.

- [ ] **Step 4: Add an accessible startup form**

Create `StartupForm.cs` using only `Label`, `TextBox`, and `Button`. Required controls and order:

```csharp
_stageLabel = new Label
{
    Text = "正在准备引擎...",
    AccessibleName = "启动状态",
    TabIndex = 0,
};


_outputTextBox = new TextBox
{
    Multiline = true,
    ReadOnly = true,
    ScrollBars = ScrollBars.Vertical,
    AccessibleName = "启动详细输出",
    TabIndex = 1,
};


_retryButton = new Button
{
    Text = "重试启动引擎",
    AccessibleName = "重试启动引擎",
    TabIndex = 2,
};
```

`Load` calls `StartEngine()`. `StartEngine()` must disable retry, call `_host.Prepare`, call `_host.StartOwned`, append every reported line to `_outputTextBox`, show `引擎已就绪。`, set `DialogResult.OK`, and close. Exceptions must display `启动失败：` plus `exception.Message`, append `exception.ToString()`, keep the form open, and re-enable retry. On close before success, call `_host.StopOwnedProcess()` and `Application.Exit()`.

When the status text changes, attempt UIA polite notification:

```csharp
_stageLabel.AccessibilityObject.RaiseAutomationNotification(
    AutomationNotificationKind.Other,
    AutomationNotificationProcessing.ImportantMostRecent,
    text);
```

If the installed net48 reference assemblies do not expose that API, replace only the notification call with `_stageLabel.Refresh()` and record the limitation in the audit.

- [ ] **Step 5: Wire the application entry point**

Replace `Program.Main` with:

```csharp
[STAThread]
private static void Main()
{
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);

    AppSettingsStore settingsStore = new AppSettingsStore();
    AppSettings settings = settingsStore.Load();
    EngineRuntime.EngineProcessHost host = new EngineRuntime.EngineProcessHost(settings);

    using (Forms.StartupForm startupForm = new Forms.StartupForm(host))
    {
        if (startupForm.ShowDialog() != DialogResult.OK)
        {
            return;
        }
    }


    try
    {
        Application.Run(new Forms.MainForm(new ApiClient.EngineClient(settings.BaseUrl, settings.Token), settings, settingsStore));
    }
    finally
    {
        host.StopOwnedProcess();
    }
}
```

- [ ] **Step 6: Run runtime and full .NET tests**

```powershell
cd musicdl-accessible\desktop
dotnet build WindowsCore.sln -c Debug
dotnet test WindowsCore.sln -c Debug --no-build
cd ..\..
```

Expected: build and all tests pass.

- [ ] **Step 7: Commit**

```powershell
git add musicdl-accessible/desktop/src/Desktop.UI musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/EngineProcessHostTests.cs
git commit -m "feat(windows): manage portable engine lifecycle from ui"
```

---
### Task 6: Add upstream check to UI and presenter

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.Models/SearchModels.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/IMainView.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeEngineClient.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`

**Interfaces:**
- Adds model `UpstreamCheck` with `Project`, `CurrentVersion`, `LatestVersion`, `UpdateAvailable`, `ReleaseUrl`, and `Error`.
- Adds `Task<UpstreamCheck> CheckUpstreamAsync(CancellationToken cancellation);` to `IEngineClient`.
- Adds presenter method `Task CheckUpstreamAsync()`.
- Adds discoverable menu action `工具/检查上游更新`.

- [ ] **Step 1: Write failing API and presenter tests**

Add API test:

```csharp
[Fact]
public async Task CheckUpstreamAsync_ReturnsSnakeCasePayload()
{
    HttpResponseMessage response = CreateJsonResponse(new
    {
        project = "CharlesPikachu/musicdl",
        current_version = "2.14.0",
        latest_version = "2.15.0",
        update_available = true,
        release_url = "https://example.com/release",
        error = "",
    });
    using HttpMessageHandlerStub handler = new HttpMessageHandlerStub(HttpStatusCode.OK, response);
    using EngineClient client = CreateClient(handler);

    UpstreamCheck result = await client.CheckUpstreamAsync(CancellationToken.None);

    Assert.True(result.UpdateAvailable);
    Assert.Equal("2.15.0", result.LatestVersion);
}
```

Add presenter test:

```csharp
[Fact]
public async Task CheckUpstream_ShowsReadableStatusWithoutChangingView()
{
    FakeEngineClient client = new FakeEngineClient();
    client.UpstreamCheck = new UpstreamCheck
    {
        Project = "CharlesPikachu/musicdl",
        CurrentVersion = "2.14.0",
        LatestVersion = "2.15.0",
        UpdateAvailable = true,
    };
    FakeMainView view = new FakeMainView();
    MainPresenter presenter = new MainPresenter(client, view);

    await presenter.CheckUpstreamAsync();

    Assert.Contains("上游有新版本：2.15.0", view.StatusText);

}
```

- [ ] **Step 2: Run tests and verify failure**

```powershell
cd musicdl-accessible\desktop
dotnet test tests/Desktop.ApiClient.Tests/Desktop.ApiClient.Tests.csproj -c Debug
dotnet test tests/Desktop.Presentation.Tests/Desktop.Presentation.Tests.csproj -c Debug
cd ..\..
```

Expected: compile FAIL because `UpstreamCheck` and `CheckUpstreamAsync` do not exist.

- [ ] **Step 3: Implement model, client, presenter, and menu**

Add to `SearchModels.cs`:

```csharp
public sealed class UpstreamCheck
{
    [JsonProperty("project")] public string Project { get; set; } = "";
    [JsonProperty("current_version")] public string CurrentVersion { get; set; } = "";
    [JsonProperty("latest_version")] public string LatestVersion { get; set; } = "";
    [JsonProperty("update_available")] public bool UpdateAvailable { get; set; }
    [JsonProperty("release_url")] public string ReleaseUrl { get; set; } = "";
    [JsonProperty("error")] public string Error { get; set; } = "";
}
```

Use C# 7.3-compatible properties: `Error` is a non-nullable `string` initialized to `""`, and callers test with `string.IsNullOrEmpty`.

Add to `IEngineClient`:

```csharp
Task<UpstreamCheck> CheckUpstreamAsync(CancellationToken cancellation);
```

Implement in `EngineClient` with the project's existing request helper:

```csharp
public async Task<UpstreamCheck> CheckUpstreamAsync(CancellationToken cancellation)
{
    string relativePath = "upstream/check";
    return await GetAsync<UpstreamCheck>(relativePath, cancellation).ConfigureAwait(false);
}
```

In `MainPresenter`, add:

```csharp
public async Task CheckUpstreamAsync()
{
    if (!BeginOperation()) return;
    try
    {
        _view.StatusText = "正在检查上游版本...";
        UpstreamCheck result = await _engineClient.CheckUpstreamAsync(CancellationToken.None);
        _view.StatusText = !string.IsNullOrEmpty(result.Error)
            ? "检查上游版本失败：" + result.Error
            : result.UpdateAvailable
                ? $"上游有新版本：{result.LatestVersion}"
                : $"已是最新版本：{result.CurrentVersion}";
    }
    catch (Exception exception)
    {
        _view.StatusText = "检查上游版本失败：" + exception.Message;
    }
    finally
    {

    }
}
```

In `MainForm.CreateMenu`, add a `工具(&T)` menu and item:

```csharp
ToolStripMenuItem upstreamCheck = CreateMenuItem(
    "CheckUpstream",
    "检查上游更新",
    null,
    (sender, arguments) => _presenter.CheckUpstreamAsync());
```

- [ ] **Step 4: Run all .NET tests**

```powershell
cd musicdl-accessible\desktop
dotnet test WindowsCore.sln -c Debug --no-build
cd ..\..
```

Expected: all API, model, presentation, and UI tests pass.

- [ ] **Step 5: Commit**

```powershell
git add musicdl-accessible/desktop/src musicdl-accessible/desktop/tests
git commit -m "feat(windows): expose readable musicdl upstream check"
```

---

### Task 7: Add the manual upstream synchronization script

**Files:**
- Create: `musicdl-accessible/scripts/Sync-UpstreamMusicDL.ps1`
- Create: `musicdl-accessible/scripts/Update-UpstreamLock.ps1`

**Interfaces:**
- Produces `Sync-UpstreamMusicDL.ps1 -Version 2.14.0`.
- Produces `Update-UpstreamLock.ps1 -LockPath <path> -Version <version> -Commit <commit>`.
- Sync installs the requested package, runs engine tests, updates `requirements-local.txt` and `UPSTREAM.md`, and restores both files if any test fails.

- [ ] **Step 1: Create the lock-update helper**

Create `musicdl-accessible/scripts/Update-UpstreamLock.ps1`:

```powershell
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string] $LockPath,
    [Parameter(Mandatory = $true)][string] $Version,
    [Parameter(Mandatory = $true)][string] $Commit
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $LockPath -PathType Leaf)) {
    throw "Lock file not found: $LockPath"
}


$backupPath = "$LockPath.pre-sync"
Copy-Item -LiteralPath $LockPath -Destination $backupPath
try {
    $lines = Get-Content -LiteralPath $LockPath
    $updated = foreach ($line in $lines) {
        if ($line -match '^-\s+stable_version:\s+') { "- stable_version: $Version" }
        elseif ($line -match '^-\s+stable_source_tag:\s+') { "- stable_source_tag: v$Version" }
        elseif ($line -match '^-\s+commit:\s+') { "- commit: $Commit" }
        elseif ($line -match '^-\s+source_url:\s+') { "- source_url: https://github.com/CharlesPikachu/musicdl/tree/v$Version" }
        elseif ($line -match '^-\s+last_reviewed:\s+') { "- last_reviewed: $(Get-Date -AsUTC -Format 'yyyy-MM-dd')" }
        else { $line }
    }
    Set-Content -LiteralPath $LockPath -Value $updated -Encoding UTF8
}
catch {
    Copy-Item -LiteralPath $backupPath -Destination $LockPath -Force
    throw
}
```

- [ ] **Step 2: Create the syncing entry point**

Create `musicdl-accessible/scripts/Sync-UpstreamMusicDL.ps1`:

```powershell
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string] $Version,
    [string] $Commit,
    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$engineRoot = Join-Path $root 'engine'
$requirementsPath = Join-Path $engineRoot 'requirements-local.txt'
$lockPath = Join-Path $engineRoot 'UPSTREAM.md'
$venvPython = Join-Path $engineRoot '.venv\Scripts\python.exe'

if (-not (Test-Path -LiteralPath $venvPython -PathType Leaf)) {
    throw "Engine virtual environment not found: $venvPython"
}

if ([string]::IsNullOrWhiteSpace($Commit)) {
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/CharlesPikachu/musicdl/git/ref/tags/v$Version" -TimeoutSec 30
    $Commit = $release.object.sha
    if ([string]::IsNullOrWhiteSpace($Commit)) {
        throw "GitHub did not return a commit for tag v$Version."
    }
}


$requirementsBackup = "$requirementsPath.pre-sync"
$lockBackup = "$lockPath.pre-sync"
Copy-Item -LiteralPath $requirementsPath -Destination $requirementsBackup
Copy-Item -LiteralPath $lockPath -Destination $lockBackup

try {
    & $venvPython -m pip install --disable-pip-version-check "musicdl==$Version"
    if ($LASTEXITCODE -ne 0) { throw "musicdl $Version installation failed." }

    if (-not $SkipTests) {
        Push-Location $engineRoot
        try {
            & $venvPython -m pytest -q
            if ($LASTEXITCODE -ne 0) { throw "Engine regression tests failed for musicdl $Version." }
        }
        finally {
            Pop-Location
        }
    }

    Set-Content -LiteralPath $requirementsPath -Value "musicdl==$Version" -Encoding UTF8
    & (Join-Path $PSScriptRoot 'Update-UpstreamLock.ps1') -LockPath $lockPath -Version $Version -Commit $Commit
    Remove-Item -LiteralPath $requirementsBackup, $lockBackup
    Write-Host "musicdl $Version is now the tested local lock version."
}
catch {
    Copy-Item -LiteralPath $requirementsBackup -Destination $requirementsPath -Force
    Copy-Item -LiteralPath $lockBackup -Destination $lockPath -Force
    throw
}
```

- [ ] **Step 3: Verify the script on the locked version**

```powershell
cd musicdl-accessible\scripts
.\Sync-UpstreamMusicDL.ps1 -Version 2.14.0
cd ..\..
```

Expected: the command exits zero, `requirements-local.txt` contains `musicdl==2.14.0`, `UPSTREAM.md` records `2.14.0`, and backup files are removed. If GitHub tag lookup is rate-limited, rerun with an explicit commit SHA. Do not change the lock without a real commit.

- [ ] **Step 4: Commit**

```powershell
git add musicdl-accessible/scripts
git commit -m "feat(windows): add tested manual upstream sync script"
```

---
### Task 8: Harden accessibility and update portable documentation

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Forms/StartupForm.cs`
- Create: `musicdl-accessible/desktop/src/Desktop.UI/Forms/SettingsForm.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- Modify: `docs/musicdl-accessible/windows-keyboard-accessibility.md`
- Modify: `docs/musicdl-accessible/windows-core-mvp-audit.md`
- Modify: `musicdl-accessible/desktop/run-engine-and-ui.ps1`

**Interfaces:**
- Preserves the existing shortcut map implemented by `ToolStripMenuItem.ShortcutKeys`.
- Documents the new portable launch path `MusicDLAccessible.exe`.
- Preserves the developer launcher as a debugging path only.

- [ ] **Step 1: Run existing accessibility assertions**

```powershell
cd musicdl-accessible\desktop
dotnet test WindowsCore.sln -c Debug --no-build
cd ..\..
```

Expected: accessible-name, Tab-order, shortcut-state, and focus-ownership tests pass.

- [ ] **Step 2: Verify startup accessibility**

Inspect `StartupForm.cs` and confirm:

- `启动状态` has `AccessibleName`;
- `启动详细输出` is read-only and named;
- Tab order is `启动状态`, `启动详细输出`, `重试启动引擎`;
- error text begins with `启动失败：`;
- retry is disabled during initialization.

Fix any mismatch before proceeding.

- [ ] **Step 3: Add an accessible settings dialog**

Create `SettingsForm.cs` using only `Label`, `TextBox`, and buttons. Bind the download field through an explicit label and accessible name:

```csharp
_downloadDirectoryLabel = new Label
{
    Text = "下载目录",
    AccessibleName = "下载目录",
    UseMnemonic = false,
    TabIndex = 0,
};

_downloadDirectoryTextBox = new TextBox
{
    AccessibleName = "下载目录",
    Text = _settings.DownloadDirectory,
    TabIndex = 1,
};

_limitLabel = new Label
{
    Text = "每音源结果数",
    AccessibleName = "每音源结果数",
    UseMnemonic = false,
    TabIndex = 2,
};

_limitUpDown = new NumericUpDown
{
    AccessibleName = "每音源结果数",
    Minimum = 1,
    Maximum = 20,
    Value = _settings.LimitPerSource,
    TabIndex = 3,
};

_saveButton = new Button
{
    Text = "保存设置",
    AccessibleName = "保存设置",
    TabIndex = 4,
};

_cancelButton = new Button
{
    Text = "取消",
    AccessibleName = "取消",
    TabIndex = 5,
};
```

The save handler must reject an empty or whitespace path, set `_settings.LimitPerSource = (int)_limitUpDown.Value;`, call `AppSettingsStore.Save`, show `设置已保存。下载目录将在下次启动引擎时生效。`, set `DialogResult.OK`, and close. The cancel handler sets `DialogResult.Cancel` and closes.

In `MainForm.CreateMenu`, add this item to `文件(&F)` before `退出`:

```csharp
ToolStripMenuItem settingsMenu = CreateMenuItem(
    "Settings",
    "设置",
    null,
    (sender, arguments) =>
    {
        using SettingsForm dialog = new SettingsForm(_settings, _settingsStore);
        dialog.ShowDialog(this);
        if (dialog.DialogResult == DialogResult.OK)
        {
            _presenter.SearchLimitPerSource = _settings.LimitPerSource;
        }
        StatusText = dialog.DialogResult == DialogResult.OK
            ? "设置已保存。下载目录将在下次启动引擎时生效。"
            : "已取消设置。";
    });
```

If `using SettingsForm dialog = ...` is rejected by C# 7.3, use the traditional `using (SettingsForm dialog = ...)` block.
- [ ] **Step 4: Update the keyboard guide**

Add this section near the top of `windows-keyboard-accessibility.md`:

```markdown
## Portable startup

1. Start `MusicDLAccessible.exe`. NVDA or Narrator may already be running.
2. Review `启动状态`, then review `启动详细输出` with the screen reader reading commands.
3. If initialization fails, press Tab to `重试启动引擎` and activate it with Enter or Space.
4. After `引擎已就绪`, the main window opens and focus enters its normal Tab order.
```

- [ ] **Step 5: Update the manual audit**

In `windows-core-mvp-audit.md`, replace the dual-launch prerequisite with:

```markdown
6. Start `musicdl-accessible\desktop\src\Desktop.UI\bin\Debug\MusicDLAccessible.exe` directly. Confirm the app reports Python 3.13, environment preparation, engine startup, and readiness through `启动状态` and `启动详细输出`.
```

Add this as the first NVDA check:

```markdown
| NV-00 | Portable startup is perceivable | Start the app with NVDA running, review startup status and output, then wait for the main window. | NVDA can read each startup stage, the error reason on failure, and the `引擎已就绪` state before the main form opens. | PENDING |  |
```

Do not change any other PENDING manual result to PASS.

- [ ] **Step 6: Preserve developer launcher**

In `run-engine-and-ui.ps1`, change the dependency import check to:

```powershell
& $pythonPath -c "import sys, uvicorn, musicdl; print(sys.version)"
```

Do not remove the launcher; it remains the developer-only dual-process debugging path.

- [ ] **Step 7: Build and test**

```powershell
cd musicdl-accessible\desktop
dotnet build WindowsCore.sln -c Debug
dotnet test WindowsCore.sln -c Debug --no-build
cd ..\..
```

Expected: build and tests pass.

- [ ] **Step 8: Commit**

```powershell
git add musicdl-accessible/desktop docs/musicdl-accessible
git commit -m "docs(windows): document portable accessible startup and audit"
```

---

### Task 9: Final integration verification and audit handoff

**Files:**
- Modify only failed implementation files if verification exposes a defect.
- Create: `docs/musicdl-accessible/windows-client-verification.md`

**Interfaces:**
- Produces the final automated verification record.
- Produces a handoff-ready manual audit with all manual checks explicitly PENDING.

- [ ] **Step 1: Run engine and desktop suites**

```powershell
cd musicdl-accessible\engine
.\.venv\Scripts\python.exe -m pytest -q
cd ..\..\musicdl-accessible\desktop
dotnet build WindowsCore.sln -c Debug
dotnet test WindowsCore.sln -c Debug --no-build
cd ..\..
```

Expected: all commands exit zero.

- [ ] **Step 2: Run a direct portable smoke launch**

Start `musicdl-accessible\desktop\src\Desktop.UI\bin\Debug\MusicDLAccessible.exe`.

Expected sequence:

1. Startup reports Python 3.13 checking.
2. Startup reports environment preparation or reuse.
3. Startup reports dependency installation or readiness.
4. Main window opens.
5. Closing the main window exits the app.
6. No orphan Uvicorn process remains.

If an orphan remains, record the PID, fix process ownership, and repeat the smoke launch.

- [ ] **Step 3: Write the verification record**

Create `docs/musicdl-accessible/windows-client-verification.md`:

```markdown
# Windows client verification record

Date: 2026-11-03

## Automated verification

- Engine pytest: PASS
- Desktop build: PASS
- Desktop tests: PASS
- Portable smoke launch: PASS or exact failure
- Engine process cleanup: PASS or exact failure

## Manual accessibility verification

- NVDA portable startup: PENDING
- NVDA search/download/cancel/retry workflow: PENDING
- Narrator portable startup: PENDING
- Narrator search/download/cancel/retry workflow: PENDING
- Keyboard-only workflow: PENDING
- High Contrast: PENDING
- DPI scaling: PENDING

Manual checks are not complete. Do not describe the MVP as released or accessibility-certified until every PENDING item is replaced by observed PASS evidence or an explicit blocker with reproduction data.
```

Use the actual UTC completion date. Keep every manual item PENDING unless it is personally performed.

- [ ] **Step 4: Check the repository**

```powershell
git diff --check
git status --short
```

Expected: no whitespace errors and no unintended modified files.

- [ ] **Step 5: Commit final verification**

```powershell
git add docs/musicdl-accessible/windows-client-verification.md
git commit -m "test(windows): record portable client verification"
```

---

## Completion Checklist

- [ ] Restored net48 WinForms solution builds and tests cleanly.
- [ ] Python engine tests pass under Python 3.13.
- [ ] `musicdl==2.14.0` remains pinned.
- [ ] App settings generate a masked local token and portable download directory.
- [ ] App can prepare Python 3.13 venv and start the local engine.
- [ ] UI closes the engine process it owns.
- [ ] `/upstream/check` works and UI shows a readable result.
- [ ] Search failures remain isolated by source.
- [ ] Download failures remain isolated by task.
- [ ] Timer polling never steals focus.
- [ ] Explicit controls and shortcuts trigger all actions.
- [ ] Startup form is accessible and keyboard-reviewable.
- [ ] NVDA workflow audit remains honestly PENDING until manually performed.
- [ ] Narrator workflow audit remains honestly PENDING until manually performed.
- [ ] No public redistribution artifact is created.









