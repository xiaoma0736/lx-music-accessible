import shutil
from collections import namedtuple
from pathlib import Path

from fastapi.testclient import TestClient

from engine.app import create_app
from engine.adapter import FakeMusicDLAdapter
from engine.models import DownloadRequest, TaskStatus
from engine.musicdl_adapter import MusicDLAdapter
from engine.search_jobs import SearchJobManager
from engine.tasks import TaskManager


LOCALIZED_SOURCES = [
    ("MiguMusicClient", "咪咕音乐"),
    ("NeteaseMusicClient", "网易云音乐"),
    ("QQMusicClient", "QQ音乐"),
    ("KuwoMusicClient", "酷我音乐"),
    ("QianqianMusicClient", "千千音乐"),
]


class EmptyClient:
    def search(self, keyword, **kwargs):
        return {}


def real_adapter(tmp_path: Path) -> MusicDLAdapter:
    return MusicDLAdapter(
        work_dir=tmp_path,
        client_factory=lambda source, work_dir, search_size: EmptyClient(),
    )


def test_sources_endpoint_and_job_snapshots_use_localized_display_names(tmp_path):
    adapter = real_adapter(tmp_path)
    manager = SearchJobManager(adapter)

    with TestClient(create_app(adapter=adapter, token="token", download_dir=tmp_path / "downloads", search_job_manager=manager)) as client:
        response = client.get("/sources", headers={"X-Engine-Token": "token"})

        assert response.status_code == 200
        assert [(item["id"], item["display_name"]) for item in response.json()] == LOCALIZED_SOURCES

        created = manager.start("hello", 1, [source_id for source_id, _ in LOCALIZED_SOURCES])
        snapshot = manager.get(created.search_job_id)
        assert [(item.source, item.display_name) for item in snapshot.sources] == LOCALIZED_SOURCES


class StartCountingAdapter(FakeMusicDLAdapter):
    def __init__(self):
        super().__init__()
        self.download_starts = 0

    def start_download(self, record, task_id, download_dir):
        self.download_starts += 1
        return super().start_download(record, task_id, download_dir)


def disk_usage_with_free_bytes(free_bytes):
    usage = namedtuple("DiskUsage", ["total", "used", "free"])
    return lambda path: usage(total=free_bytes + 1, used=1, free=free_bytes)


def wait_finished(manager, task_id):
    from time import monotonic, sleep

    deadline = monotonic() + 2
    while monotonic() < deadline:
        manager.poll_once()
        task = manager.get(task_id)
        if task.status in {TaskStatus.completed, TaskStatus.failed, TaskStatus.cancelled}:
            return task
        sleep(0.01)
    raise AssertionError("task did not finish")


def test_known_size_download_requires_expected_size_plus_64_mib(tmp_path, monkeypatch):
    adapter = StartCountingAdapter()
    manager = TaskManager(adapter, tmp_path)
    song = next(iter(adapter.search("hello").response.results.values()))[0]
    required = song.file_size_bytes + 64 * 1024 * 1024
    monkeypatch.setattr(shutil, "disk_usage", disk_usage_with_free_bytes(required - 1))

    created = manager.create(DownloadRequest(song_id=song.song_id))
    task = wait_finished(manager, created.task_id)

    assert task.status is TaskStatus.failed
    assert task.error_code == "disk_space_low"
    assert task.error_message == "磁盘空间不足。请清理下载目录所在磁盘。"
    assert adapter.download_starts == 0


def test_unknown_size_download_requires_at_least_64_mib(tmp_path, monkeypatch):
    adapter = StartCountingAdapter()
    manager = TaskManager(adapter, tmp_path)
    song = next(iter(adapter.search("hello").response.results.values()))[0].model_copy(deep=True)
    song.file_size_bytes = None
    record = adapter.get_record(song.song_id)
    record.song = song
    monkeypatch.setattr(shutil, "disk_usage", disk_usage_with_free_bytes(64 * 1024 * 1024 - 1))

    created = manager.create(DownloadRequest(song_id=song.song_id))
    task = wait_finished(manager, created.task_id)

    assert task.status is TaskStatus.failed
    assert task.error_code == "disk_space_low"
    assert "磁盘空间不足" in task.error_message
    assert adapter.download_starts == 0


class OutsideDownloadHandle:
    def __init__(self, file_path: Path):
        self._file_path = file_path
        self.finished = False

    def poll(self):
        self._file_path.parent.mkdir(parents=True, exist_ok=True)
        self._file_path.write_bytes(b"audio")
        self.finished = True

    def is_finished(self):
        return self.finished

    def succeeded(self):
        return True

    def file_path(self):
        return self._file_path

    def downloaded_bytes(self):
        return 5

    def total_bytes(self):
        return 5

    def failure(self):
        return None

    def cancel(self):
        pass


class OutsidePathAdapter(FakeMusicDLAdapter):
    def __init__(self, outside_path: Path):
        super().__init__()
        self.outside_path = outside_path

    def start_download(self, record, task_id, download_dir):
        return OutsideDownloadHandle(self.outside_path)


def test_completed_task_does_not_expose_path_outside_download_root(tmp_path):
    outside = tmp_path.parent / "outside" / "song.mp3"
    adapter = OutsidePathAdapter(outside)
    manager = TaskManager(adapter, tmp_path / "downloads")
    song = next(iter(adapter.search("hello").response.results.values()))[0]

    created = manager.create(DownloadRequest(song_id=song.song_id))
    task = wait_finished(manager, created.task_id)

    assert task.status is TaskStatus.failed
    assert task.file_path is None
    assert task.file_available is False
    assert task.error_code == "file_not_available"
