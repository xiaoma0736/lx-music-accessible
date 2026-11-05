import time
from pathlib import Path

from engine.adapter import FakeMusicDLAdapter
from engine.models import DownloadRequest, TaskStatus
from engine.tasks import TaskManager


def first_song(adapter):
    return next(iter(adapter.search("hello").response.results.values()))[0]


def wait_finished(manager, task_id):
    for _ in range(100):
        manager.poll_once()
        task = manager.get(task_id)
        if task.status in {
            TaskStatus.completed,
            TaskStatus.failed,
            TaskStatus.cancelled,
        }:
            return task
        time.sleep(0.01)
    raise AssertionError("task did not finish")


def test_download_completes(tmp_path: Path):
    adapter = FakeMusicDLAdapter()
    manager = TaskManager(adapter, tmp_path)
    song = first_song(adapter)
    created = manager.create(DownloadRequest(song_id=song.song_id))
    task = wait_finished(manager, created.task_id)
    assert task.status is TaskStatus.completed
    assert task.file_available
    assert task.progress == 100


def test_cancel_running_download(tmp_path: Path):
    adapter = FakeMusicDLAdapter()
    manager = TaskManager(adapter, tmp_path)
    song = first_song(adapter)
    created = manager.create(DownloadRequest(song_id=song.song_id))
    cancelled = manager.cancel(created.task_id)
    assert cancelled.status in {TaskStatus.queued, TaskStatus.parsing, TaskStatus.downloading}
    task = wait_finished(manager, created.task_id)
    assert task.status is TaskStatus.cancelled
    assert manager.events()[-1]["type"] == "download.cancelled"


def test_retry_creates_new_task(tmp_path: Path):
    adapter = FakeMusicDLAdapter()
    manager = TaskManager(adapter, tmp_path)
    song = first_song(adapter)
    original = manager.create(DownloadRequest(song_id=song.song_id))
    completed = wait_finished(manager, original.task_id)
    retried = manager.retry(completed.task_id)
    assert retried.task_id != completed.task_id
    assert retried.status is TaskStatus.queued


def test_unknown_task_raises_not_found(tmp_path: Path):
    manager = TaskManager(FakeMusicDLAdapter(), tmp_path)
    try:
        manager.get("missing")
    except Exception as error:
        assert error.code.value == "not_found"
    else:
        raise AssertionError("Expected EngineError")
