# musicdl Accessible Engine MVP Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax.

**Goal:** Build the authenticated Python Engine API for search, download tasks, cancellation, completed-file transfer, settings, and events.

**Architecture:** FastAPI exposes the stable contract; `MusicDLAdapterLike` isolates musicdl; `TaskManager` owns task state; `DownloadHandle` isolates execution and cancellation.

**Tech Stack:** Python 3.11+, FastAPI, Pydantic v2, pytest, Uvicorn, musicdl 2.14.0 as a local noncommercial dependency.

## Global Constraints

- Personal, noncommercial use only; do not redistribute packaged derivatives.
- Stable upstream lock is `musicdl == 2.14.0`.
- Default sources are `MiguMusicClient`, `NeteaseMusicClient`, `QQMusicClient`, `KuwoMusicClient`, `QianqianMusicClient`.
- Every task, settings, and file endpoint requires `X-Engine-Token`.
- One source failure must not fail the complete search response.
- File API may expose only a completed task's bound file inside the engine download root.
- Engine plan root is `musicdl-accessible/engine/`.
- Windows and Android clients are separate later plans.

## File Structure

```text
musicdl-accessible/engine/
  pyproject.toml
  requirements-local.txt
  UPSTREAM.md
  engine/
    __init__.py
    errors.py
    models.py
    adapter.py
    downloader.py
    worker.py
    tasks.py
    event_bus.py
    app.py
  scripts/
    __init__.py
    check_upstream.py
  tests/
    test_import.py
    test_models.py
    test_adapter.py
    test_downloader.py
    test_tasks.py
    test_api.py
    test_upstream_script.py
    conftest.py
```

---

### Task 1: Scaffold the Engine package

**Files:**
- Create: `musicdl-accessible/engine/pyproject.toml`
- Create: `musicdl-accessible/engine/requirements-local.txt`
- Create: `musicdl-accessible/engine/engine/__init__.py`
- Create: `musicdl-accessible/engine/tests/test_import.py`

**Interfaces:**
- Produces importable Python package `engine`.
- Produces pytest root `musicdl-accessible/engine`.

- [x] Step 1: Create `pyproject.toml`.

```toml
[build-system]
requires = ["setuptools>=68"]
build-backend = "setuptools.build_meta"

[project]
name = "musicdl-accessible-engine"
version = "0.1.0"
description = "Accessible local API around musicdl"
requires-python = ">=3.11"
dependencies = [
  "fastapi>=0.115,<1",
  "uvicorn[standard]>=0.32,<1",
  "pydantic>=2.8,<3",
  "httpx>=0.27,<1"
]

[project.optional-dependencies]
test = ["pytest>=8,<9"]

[tool.pytest.ini_options]
testpaths = ["tests"]
addopts = "-ra"
```

Create `requirements-local.txt`:

```text
# Personal local development dependency. Do not redistribute the derived package.
-e ../../musicdl
```

Create `engine/__init__.py`:

```python
"""Accessible local API around musicdl."""
```

- [x] Step 2: Write `tests/test_import.py`.

```python
def test_engine_package_imports():
    import engine
    assert engine.__doc__ is not None
```

- [x] Step 3: Run `python -m pytest tests/test_import.py -v`; expect `1 passed`.

- [x] Step 4: From `D:\000\codex`, run:

```powershell
python -m pip install -e .\musicdl
python -m pip install -e ".\musicdl-accessible\engine[test]"
```

Expected: both editable installs succeed.

- [x] Step 5: Commit only these files:

```bash
git add musicdl-accessible/engine/pyproject.toml musicdl-accessible/engine/requirements-local.txt musicdl-accessible/engine/engine/__init__.py musicdl-accessible/engine/tests/test_import.py
git commit -m "feat(engine): scaffold accessible engine service"
```

---

### Task 2: Define stable models and typed errors

**Files:**
- Create: `engine/models.py`, `engine/errors.py`, `tests/test_models.py`.

**Interfaces:**
- `TaskStatus`: `queued|parsing|downloading|completed|failed|cancelled`.
- `EngineErrorCode`: `unauthorized|invalid_request|not_found|source_search_failed|download_start_failed|task_not_cancellable|file_not_available|engine_unavailable`.
- Models: `SourceInfo`, `Song`, `SourceSearchResult`, `SearchResponse`, `DownloadRequest`, `DownloadTask`, `EngineSettings`, `EngineInfo`.
- Error: `EngineError(code, message, details=None)` with `status_code`.

- [x] Step 1: Write `tests/test_models.py`.

```python
from engine.models import DownloadTask, EngineInfo, SearchResponse, Song, TaskStatus

def test_song_model_uses_snake_case():
    song = Song(song_id="abc", source="NeteaseMusicClient", title="Title", artists=["Artist"], album="Album", ext="mp3", quality="standard", file_size_bytes=123, duration_s=180, downloadable=True)
    assert song.model_dump()["file_size_bytes"] == 123

def test_failed_source_is_isolated():
    response = SearchResponse(keyword="hello", results={}, failures=[{"source": "QQMusicClient", "code": "source_search_failed", "message": "blocked"}])
    assert response.failures[0]["source"] == "QQMusicClient"

def test_new_task_defaults():
    task = DownloadTask(task_id="t1", song_id="abc", source="MiguMusicClient", title="Title", artists=["Artist"], album="Album", created_at="2026-10-28T00:00:00Z")
    assert task.status is TaskStatus.queued and task.progress == 0 and not task.file_available

def test_engine_info_locks_upstream():
    info = EngineInfo(engine_version="0.1.0", api_version="v1", musicdl_version="2.14.0")
    assert info.musicdl_version == "2.14.0"
```

- [x] Step 2: Run and verify failure: `python -m pytest tests/test_models.py -v` fails with `ModuleNotFoundError`.

- [x] Step 3: Implement `models.py` with Pydantic v2. Required fields are exactly:

```python
class Song(BaseModel):
    song_id: str
    source: str
    title: str
    artists: list[str] = []
    album: str | None = None
    ext: str | None = None
    quality: str | None = None
    file_size_bytes: int | None = None
    duration_s: int | None = None
    bitrate: int | None = None
    cover_url: str | None = None
    downloadable: bool = False

class SearchResponse(BaseModel):
    keyword: str
    results: dict[str, list[Song]]
    failures: list[dict] = []

class DownloadRequest(BaseModel):
    song_id: str

class DownloadTask(BaseModel):
    task_id: str
    song_id: str
    source: str
    title: str
    artists: list[str] = []
    album: str | None = None
    status: TaskStatus = TaskStatus.queued
    progress: int = 0
    downloaded_bytes: int = 0
    total_bytes: int | None = None
    speed_bytes_per_second: int | None = None
    error_code: str | None = None
    error_message: str | None = None
    created_at: str
    completed_at: str | None = None
    file_path: str | None = None
    file_available: bool = False

class EngineSettings(BaseModel):
    enabled_sources: list[str]
    download_dir: str
    max_concurrent_downloads: int = Field(default=2, ge=1, le=5)
    request_timeout_seconds: int = Field(default=30, ge=5, le=300)

class EngineInfo(BaseModel):
    engine_version: str
    api_version: str
    musicdl_version: str
    status: str = "ok"
```

Implement `errors.py` with the eight enum codes and status map `401,422,404,207,502,409,409,503`.

- [x] Step 4: Run `python -m pytest tests/test_models.py -v`; expect `4 passed`.

- [x] Step 5: Commit `engine/models.py engine/errors.py tests/test_models.py` with message `feat(engine): define stable API contract models`.

---

### Task 3: Implement adapter boundary and deterministic offline adapter

**Files:**
- Create: `engine/adapter.py`, `tests/test_adapter.py`.

**Interfaces:**
- Dataclasses: `SongRecord(song: Song, raw: dict)`, `SearchPage(response: SearchResponse, records: dict[str, SongRecord])`.
- Protocols: `DownloadHandle` and `MusicDLAdapterLike`.
- `MusicDLAdapterLike.sources() -> list[SourceInfo]`.
- `MusicDLAdapterLike.search(keyword: str, limit_per_source: int = 5) -> SearchPage`.
- `MusicDLAdapterLike.get_record(song_id: str) -> SongRecord`.
- `MusicDLAdapterLike.start_download(record: SongRecord, task_id: str) -> DownloadHandle`.
- `DownloadHandle`: `poll`, `is_finished`, `succeeded`, `file_path`, `downloaded_bytes`, `total_bytes`, `failure`, `cancel`.
- Class: `FakeMusicDLAdapter`, returning `MiguMusicClient` and `NeteaseMusicClient`, one downloadable song, and one simulated `QQMusicClient` failure.

- [x] Step 1: Write tests/test_adapter.py.

```python
from engine.adapter import FakeMusicDLAdapter

def test_fake_sources():
    assert [s.id for s in FakeMusicDLAdapter().sources()] == ["MiguMusicClient", "NeteaseMusicClient"]

def test_fake_search_is_partially_successful_and_cached():
    adapter = FakeMusicDLAdapter()
    page = adapter.search("hello")
    song = page.response.results["MiguMusicClient"][0]
    assert song.downloadable
    assert page.response.failures[0]["source"] == "QQMusicClient"
    assert adapter.get_record(song.song_id).raw["title"] == "Fake Song"

def test_fake_song_id_is_stable():
    adapter = FakeMusicDLAdapter()
    first = adapter.search("hello").response.results["MiguMusicClient"][0].song_id
    second = adapter.search("hello").response.results["MiguMusicClient"][0].song_id
    assert first == second
```

- [x] Step 2: Run and verify `ModuleNotFoundError`.

- [x] Step 3: Implement adapter.py. Song IDs must be generated by SHA-256 over source, title, artists, album, and download URL, truncated to 32 hex characters. Cache every downloadable `SongRecord` in `adapter.records`. `FakeDownloadHandle` import must be deferred into `start_download` to avoid a circular import.

- [x] Step 4: Run `python -m pytest tests/test_adapter.py -v`; expect `3 passed`.

- [x] Step 5: Commit `engine/adapter.py tests/test_adapter.py` with `feat(engine): add musicdl adapter boundary`.

---

### Task 4: Implement cancellable download execution

**Files:**
- Create: `engine/downloader.py`, `engine/worker.py`, `tests/test_downloader.py`.

**Interfaces:**
- `FakeDownloadHandle(record, task_id, output_dir=None, delay_seconds=0.05)`.
- `ProcessDownloadHandle(record, task_id, work_dir, timeout_seconds=30)`.
- `download_worker(payload_path: Path, result_path: Path)` runs in `python -m engine.worker`.
- `ProcessDownloadHandle.start()` launches a child process; `cancel()` terminates it; `poll()` reconciles child result and prevents cancelled work from reporting success.

- [x] Step 1: Write tests/test_downloader.py.

```python
import time
from pathlib import Path
from engine.adapter import FakeMusicDLAdapter
from engine.downloader import FakeDownloadHandle

def completed_handle(tmp_path: Path):
    adapter = FakeMusicDLAdapter()
    record = next(iter(adapter.search("hello").records.values()))
    return FakeDownloadHandle(record=record, task_id="t1", output_dir=tmp_path, delay_seconds=0)

def test_fake_handle_completes(tmp_path: Path):
    handle = completed_handle(tmp_path)
    while not handle.is_finished(): handle.poll()
    assert handle.succeeded() and handle.file_path().exists()

def test_fake_handle_cancels(tmp_path: Path):
    adapter = FakeMusicDLAdapter(); page = adapter.search("hello"); record = next(iter(page.records.values()))
    handle = FakeDownloadHandle(record=record, task_id="t1", output_dir=tmp_path, delay_seconds=1)
    handle.cancel()
    while not handle.is_finished(): handle.poll(); time.sleep(.01)
    assert not handle.succeeded() and handle.failure() == "cancelled"
```

- [x] Step 2: Run and verify `ModuleNotFoundError`.

- [x] Step 3: Implement downloader.py and worker.py. The real child worker loads a pickled payload, reconstructs `SongInfo`, creates a one-source `MusicClient`, calls `download`, and writes a JSON result. It must never write the engine token into payload or result. `ProcessDownloadHandle` polls the growing output file and uses child termination as cancellation.

- [x] Step 4: Run `python -m pytest tests/test_downloader.py -v`; expect `2 passed`.

- [x] Step 5: Commit `engine/downloader.py engine/worker.py tests/test_downloader.py` with `feat(engine): add cancellable download execution`.

---

### Task 5: Implement events and task management

**Files:**
- Create: `engine/event_bus.py`, `engine/tasks.py`, `tests/test_tasks.py`.

**Interfaces:**
- `EventBus.publish(event_type, task_id=None, data=None) -> dict`.
- `EventBus.events(after_id=0, limit=100) -> list[dict]`.
- `TaskManager(adapter, download_dir, max_concurrent_downloads=2)`.
- `TaskManager.create(request) -> DownloadTask`.
- `TaskManager.list_tasks() -> list[DownloadTask]`.
- `TaskManager.get(task_id) -> DownloadTask`.
- `TaskManager.cancel(task_id) -> DownloadTask`.
- `TaskManager.retry(task_id) -> DownloadTask`.
- `TaskManager.file_path(task_id) -> Path`.
- `TaskManager.poll_once() -> None`.
- `TaskManager.events(after_id=0) -> list[dict]`.
- `TaskManager` must compute `DownloadTask.speed_bytes_per_second` from polling deltas; it may be `null` before the second poll.

- [x] Step 1: Write tests/test_tasks.py.

```python
import time
from pathlib import Path
from engine.adapter import FakeMusicDLAdapter
from engine.models import DownloadRequest, TaskStatus
from engine.tasks import TaskManager

def wait_finished(manager, task_id):
    for _ in range(100):
        manager.poll_once(); task = manager.get(task_id)
        if task.status in {TaskStatus.completed, TaskStatus.failed, TaskStatus.cancelled}: return task
        time.sleep(.01)
    raise AssertionError("task did not finish")

def test_download_completes(tmp_path: Path):
    manager = TaskManager(FakeMusicDLAdapter(), tmp_path)
    song = next(iter(manager.adapter.search("hello").response.results.values()))[0]
    task = wait_finished(manager, manager.create(DownloadRequest(song_id=song.song_id)).task_id)
    assert task.status is TaskStatus.completed and task.file_available and task.progress == 100

def test_cancel_running_download(tmp_path: Path):
    manager = TaskManager(FakeMusicDLAdapter(), tmp_path)
    song = next(iter(manager.adapter.search("hello").response.results.values()))[0]
    task = manager.create(DownloadRequest(song_id=song.song_id)); manager.cancel(task.task_id)
    assert wait_finished(manager, task.task_id).status is TaskStatus.cancelled

def test_retry_creates_new_task(tmp_path: Path):
    manager = TaskManager(FakeMusicDLAdapter(), tmp_path)
    song = next(iter(manager.adapter.search("hello").response.results.values()))[0]
    task = wait_finished(manager, manager.create(DownloadRequest(song_id=song.song_id)).task_id)
    assert manager.retry(task.task_id).task_id != task.task_id
```

- [x] Step 2: Run and verify `ModuleNotFoundError`.

- [x] Step 3: Implement event_bus.py and tasks.py. Models must import `Field` from Pydantic and define `SearchRequest(keyword: str, limit_per_source: int = 5)`.
Events must include monotonic integer `id`, `type`, `task_id`, `data`, UTC ISO `created_at`. The manager must emit `download.started`, `download.completed`, `download.failed`, and `download.cancelled`. Retry creates a new task; it never mutates the original. File path resolution must ensure `download_root` appears in `path.parents`.

- [x] Step 4: Run `python -m pytest tests/test_tasks.py -v`; expect `3 passed`.

- [x] Step 5: Commit `engine/event_bus.py engine/tasks.py tests/test_tasks.py` with `feat(engine): add download task manager and events`.

---

### Task 6: Expose authenticated FastAPI endpoints

**Files:**
- Create: `engine/app.py`, `tests/conftest.py`, `tests/test_api.py`.

**Interfaces:**
- Factory: `create_app(adapter=None, token="change-me", download_dir=None) -> FastAPI`.
- Auth header: `X-Engine-Token`.
- Routes: `GET /health`, `GET /sources`, `POST /search`, `POST /downloads`, `GET /downloads`, `GET /downloads/{task_id}`, `POST /downloads/{task_id}/cancel`, `POST /downloads/{task_id}/retry`, `GET /downloads/{task_id}/file`, `GET /settings`, `PUT /settings`, `GET /events`.
- Error body: `{"detail":{"code":string,"message":string,"details":object}}`.

- [x] Step 1: Write tests/conftest.py.

```python
import pytest
from fastapi.testclient import TestClient
from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

@pytest.fixture()
def adapter(): return FakeMusicDLAdapter()

@pytest.fixture()
def client(tmp_path, adapter):
    app = create_app(adapter=adapter, token="test-token", download_dir=tmp_path / "downloads")
    with TestClient(app) as value: yield value
```

- [x] Step 2: Write tests/test_api.py.

```python
AUTH = {"X-Engine-Token": "test-token"}

def first_song(client):
    return client.post("/search", json={"keyword":"hello"}, headers=AUTH).json()["results"]["MiguMusicClient"][0]

def test_health_requires_token(client):
    assert client.get("/health").status_code == 401
    assert client.get("/health", headers=AUTH).json()["musicdl_version"] == "2.14.0"

def test_search_partial_failure(client):
    body = client.post("/search", json={"keyword":"hello"}, headers=AUTH).json()
    assert body["results"]["MiguMusicClient"][0]["downloadable"]
    assert body["failures"][0]["source"] == "QQMusicClient"

def test_download_lifecycle(client):
    song = first_song(client)
    task_id = client.post("/downloads", json={"song_id":song["song_id"]}, headers=AUTH).json()["task_id"]
    for _ in range(100):
        task = client.get(f"/downloads/{task_id}", headers=AUTH).json()
        if task["status"] in {"completed","failed"}: break
    assert task["status"] == "completed"
    assert client.get(f"/downloads/{task_id}/file", headers=AUTH).content == b"fake audio"

def test_unknown_song(client):
    response = client.post("/downloads", json={"song_id":"missing"}, headers=AUTH)
    assert response.status_code == 404 and response.json()["detail"]["code"] == "not_found"

def test_settings_round_trip(client, tmp_path):
    payload = {"enabled_sources":["MiguMusicClient"],"download_dir":str(tmp_path/"downloads"),"max_concurrent_downloads":2,"request_timeout_seconds":30}
    assert client.put("/settings", json=payload, headers=AUTH).json()["enabled_sources"] == ["MiguMusicClient"]
```

- [x] Step 3: Implement app.py. Register an `EngineError` exception handler. Read token through `X-Engine-Token` and raise `EngineError(EngineErrorCode.unauthorized, "Invalid engine token.")` on mismatch. Inject one adapter and one `TaskManager` into `create_app`; do not use globals. Return `FileResponse` only through `TaskManager.file_path`. `/events` accepts integer `after_id`, calls `poll_once`, and returns `{"events":[...]}`.

- [x] Step 4: Run complete suite: `python -m pytest -v`; expect all tests pass.

- [x] Step 5: Manual smoke test:

```powershell
python -m uvicorn engine.app:create_app --factory --host 127.0.0.1 --port 8765
```

Second window:

```powershell
$h=@{'X-Engine-Token'='change-me'}; Invoke-RestMethod -Headers $h http://127.0.0.1:8765/health
```

Expected: JSON with `status="ok"`. Stop with `Ctrl+C`.

- [x] Step 6: Commit `engine/app.py tests/conftest.py tests/test_api.py` with `feat(engine): expose authenticated local API`.

---

### Task 7: Lock upstream and add release checker

**Files:**
- Create: `UPSTREAM.md`, `scripts/__init__.py`, `scripts/check_upstream.py`, `tests/test_upstream_script.py`.

**Interfaces:**
- `read_lock(path: Path) -> dict[str, str]`.
- `check_lock(lock: dict[str, str]) -> list[str]`.
- `UPSTREAM.md` must parse these fields: `project`, `stable_version`, `stable_source_tag`, `channel`, `last_reviewed`.
- Required values: `project=CharlesPikachu/musicdl`, `stable_version=2.14.0`, `channel=stable`.

- [x] Step 1: Create `UPSTREAM.md` with those five fields and this rule: stable cannot upgrade until search, download start, completion, cancellation, and all five default sources pass compatibility checks.

- [x] Step 2: Write test:

```python
from pathlib import Path
from scripts.check_upstream import check_lock, read_lock

def test_upstream_lock_is_valid():
    lock = read_lock(Path("UPSTREAM.md"))
    assert lock["stable_version"] == "2.14.0"
    assert check_lock(lock) == []
```

- [x] Step 3: Implement checker. `read_lock` parses lines matching `- name: value`. `check_lock` validates all three required values and queries `https://api.github.com/repos/{project}/releases/latest` with a 15-second timeout. Return a problem string instead of raising for GitHub/network failure. Exit code is 1 only when problems exist.

- [x] Step 4: Run:

```powershell
python -m pytest -v
python scripts/check_upstream.py
```

Expected: full suite passes; checker exits 0 when upstream latest is 2.14.0 and network is reachable. A network error may be recorded as a checker problem but does not invalidate this task if the lock parsing test passes.

- [x] Step 5: Commit `UPSTREAM.md scripts/__init__.py scripts/check_upstream.py tests/test_upstream_script.py` with `chore(engine): track musicdl upstream compatibility`.

---

## Engine Completion Checklist

- [x] `python -m pytest -v` passes from `musicdl-accessible/engine`.
- [x] `python scripts/check_upstream.py` passes or reports only a reachable-network release difference.
- [x] Invalid or missing token returns HTTP 401 and code `unauthorized`.
- [x] Partial search failure is returned in `SearchResponse.failures`.
- [x] Download can be cancelled while running.
- [x] Polling updates `downloaded_bytes`, `progress`, and `speed_bytes_per_second` when size data is available.
- [x] Completed file transfer works only for completed, available, safely bound files.
- [x] `UPSTREAM.md` records musicdl `2.14.0`.
- [x] No UI code imports musicdl directly.



## Execution Addendum — 2026-11-02

Implemented on branch `feature/musicdl-engine-mvp` in worktree `.worktrees/musicdl-engine-mvp`.

Execution adjustments:

- The local upstream checkout is outside the isolated worktree; install it separately with `pip install -e <path-to-private-musicdl-checkout>`. `requirements-local.txt` pins `musicdl==2.14.0`.
- Added `engine/musicdl_adapter.py` so the production app defaults to the real musicdl search adapter; `FakeMusicDLAdapter` remains available for offline API tests.
- Added a real `ProcessDownloadHandle` integration test using musicdl's preloaded-content path.
- Production `create_app()` now requires `ENGINE_TOKEN` when no token argument is supplied.
- `MusicClient` must be imported from `musicdl.musicdl`, not the package root.
- GitHub upstream release check was rate-limited (HTTP 403) during final verification; offline lock parsing and release-difference tests passed.
