import time
from pathlib import Path

from engine.adapter import SongRecord
from engine.models import DownloadRequest, Song
from engine.tasks import TaskManager


class FailingStartAdapter:
    def __init__(self):
        self.song = Song(
            song_id="permission-test",
            source="MiguMusicClient",
            title="Permission Test",
            artists=["Artist"],
            ext=".mp3",
            downloadable=True,
        )

    def get_record(self, song_id: str) -> SongRecord:
        return SongRecord(song=self.song, raw={})

    def start_download(self, record, task_id, download_dir):
        raise PermissionError(13, "Permission denied")


def test_permission_error_becomes_actionable_directory_message(tmp_path: Path):
    manager = TaskManager(FailingStartAdapter(), tmp_path)
    created = manager.create(DownloadRequest(song_id="permission-test"))
    deadline = time.monotonic() + 2
    while time.monotonic() < deadline:
        task = manager.get(created.task_id)
        if task.status.value != "queued":
            break
        time.sleep(0.01)
    else:
        raise AssertionError("download start did not finish")

    assert task.status.value == "failed"
    assert task.error_code == "download_directory_access_denied"
    assert task.error_message == "下载目录访问被 Windows 拒绝。请在设置中选择其他目录。"
    assert "PermissionError" not in task.error_message
