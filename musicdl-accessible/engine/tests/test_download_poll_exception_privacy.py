import time
import logging
from fastapi.testclient import TestClient

from engine.app import create_app
from engine.adapter import SongRecord
from engine.models import DownloadRequest, Song, TaskStatus
from engine.tasks import TaskManager


AUTH = {"X-Engine-Token": "test-token"}
UNKNOWN_MESSAGE = "发生未分类错误。请重试；如果持续失败，请查看诊断信息。"
FILE_UNAVAILABLE_MESSAGE = "下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。"


class CapturingHandler(logging.Handler):
    def __init__(self):
        super().__init__()
        self.records = []

    def emit(self, record):
        self.records.append(record)


def make_logger():
    logger = logging.getLogger("musicdl.test.poll.exception")
    for handler in list(logger.handlers):
        logger.removeHandler(handler)
    handler = CapturingHandler()
    logger.addHandler(handler)
    logger.setLevel(logging.INFO)
    logger.propagate = False
    return logger, handler


class DownloadSongAdapter:
    def __init__(self, handle):
        self.handle = handle
        self.song = Song(
            song_id="poll-failure",
            source="MiguMusicClient",
            title="Poll Failure",
            artists=["Artist"],
            downloadable=True,
        )

    def sources(self):
        return []

    def search(self, keyword, limit_per_source=5, sources=None):
        raise NotImplementedError

    def get_record(self, song_id):
        return SongRecord(song=self.song, raw={})

    def start_download(self, record, task_id, download_dir):
        return self.handle


class ThrowingPollHandle:
    def __init__(self, message):
        self.message = message
        self.finished = False

    def poll(self):
        raise RuntimeError(self.message)

    def is_finished(self):
        return self.finished

    def succeeded(self):
        return False

    def file_path(self):
        return None

    def downloaded_bytes(self):
        return 0

    def total_bytes(self):
        return 128

    def failure(self):
        return "unknown"

    def cancel(self):
        pass


class MissingFileHandle:
    def __init__(self, path):
        self.path = path
        self.finished = False

    def poll(self):
        self.finished = True

    def is_finished(self):
        return self.finished

    def succeeded(self):
        return True

    def file_path(self):
        return self.path

    def downloaded_bytes(self):
        return 128

    def total_bytes(self):
        return 128

    def failure(self):
        return None

    def cancel(self):
        pass


def wait_for_status(manager, task_id, status):
    deadline = time.monotonic() + 2
    task = manager.get(task_id)
    while time.monotonic() < deadline:
        manager.poll_once()
        task = manager.get(task_id)
        if task.status is status:
            return task
        time.sleep(0.01)
    raise AssertionError(f"task did not reach {status}; reached {task.status}")


def test_poll_exception_is_cataloged_private_and_logged_with_redacted_detail(tmp_path):
    logger, handler = make_logger()
    raw_detail = "poll request failed token=audit-token-secret Cookie: audit-cookie-secret"
    manager = TaskManager(
        DownloadSongAdapter(ThrowingPollHandle(raw_detail)),
        tmp_path,
        event_logger=logger,
    )

    created = manager.create(DownloadRequest(song_id="poll-failure"))
    deadline = time.monotonic() + 2
    while time.monotonic() < deadline and manager.get(created.task_id).status != TaskStatus.downloading:
        time.sleep(0.01)
    if manager.get(created.task_id).status != TaskStatus.downloading:
        raise AssertionError("download task did not enter polling state")
    manager.poll_once()
    task = manager.get(created.task_id)

    assert task.status is TaskStatus.failed
    assert task.error_code == "unknown"
    assert task.error_message == UNKNOWN_MESSAGE
    assert "audit-token-secret" not in task.error_message
    assert "audit-cookie-secret" not in task.error_message
    assert raw_detail not in task.error_message

    failed_events = [event for event in manager.events() if event["type"] == "download.failed"]
    assert failed_events[-1]["data"] == {
        "error_code": "unknown",
        "message": UNKNOWN_MESSAGE,
    }
    assert "audit-token-secret" not in str(manager.events())
    assert "audit-cookie-secret" not in str(manager.events())
    assert raw_detail not in str(manager.events())

    technical_logs = [
        record for record in handler.records
        if getattr(record, "event", "") == "download.poll_failed"
    ]
    assert technical_logs
    log_text = "\n".join(logging.Formatter("%(message)s").format(record) for record in technical_logs)
    assert "RuntimeError" in log_text
    assert "poll request failed" in log_text
    assert "REDACTED" in log_text
    assert "audit-token-secret" not in log_text
    assert "audit-cookie-secret" not in log_text


def test_poll_exception_detail_is_absent_from_download_events_and_diagnostics_apis(tmp_path):
    raw_detail = "API poll failed token=audit-token-secret Cookie: audit-cookie-secret"
    app = create_app(
        adapter=DownloadSongAdapter(ThrowingPollHandle(raw_detail)),
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as client:
        created = client.post(
            "/downloads",
            json={"song_id": "poll-failure"},
            headers=AUTH,
        )
        assert created.status_code == 200
        task_id = created.json()["task_id"]

        task = {}
        deadline = time.monotonic() + 2
        while time.monotonic() < deadline:
            task = client.get(f"/downloads/{task_id}", headers=AUTH).json()
            if task.get("status") == "failed":
                break
        assert task["status"] == "failed"
        assert task["error_code"] == "unknown"
        assert task["error_message"] == UNKNOWN_MESSAGE

        listed = client.get("/downloads", headers=AUTH).json()
        events = client.get("/events", headers=AUTH).json()["events"]
        diagnostics = client.get("/diagnostics", headers=AUTH).text

        visible_text = str(task) + str(listed) + str(events) + diagnostics
        assert "audit-token-secret" not in visible_text
        assert "audit-cookie-secret" not in visible_text
        assert "RuntimeError" not in visible_text
        assert "API poll failed" not in visible_text


def test_non_secret_poll_failure_gets_stable_action_and_keeps_technical_logging(tmp_path):
    logger, handler = make_logger()
    manager = TaskManager(
        DownloadSongAdapter(ThrowingPollHandle("ConnectError: connection timed out during poll")),
        tmp_path,
        event_logger=logger,
    )
    created = manager.create(DownloadRequest(song_id="poll-failure"))

    deadline = time.monotonic() + 2
    while time.monotonic() < deadline and manager.get(created.task_id).status != TaskStatus.downloading:
        time.sleep(0.01)
    manager.poll_once()
    task = manager.get(created.task_id)

    assert task.status is TaskStatus.failed
    assert task.error_code == "network_unavailable"
    assert task.error_message == "网络连接不可用。请检查网络或代理设置后重试。"
    technical_logs = [
        record for record in handler.records
        if getattr(record, "event", "") == "download.poll_failed"
    ]
    assert technical_logs
    log_text = "\n".join(logging.Formatter("%(message)s").format(record) for record in technical_logs)
    assert "ConnectError" in log_text
    assert "connection timed out during poll" in log_text


def test_successful_download_with_missing_file_uses_actionable_catalog_and_keeps_path_guard(tmp_path):
    reported_path = tmp_path / "missing-after-success.mp3"
    manager = TaskManager(DownloadSongAdapter(MissingFileHandle(reported_path)), tmp_path)
    created = manager.create(DownloadRequest(song_id="poll-failure"))

    task = wait_for_status(manager, created.task_id, TaskStatus.failed)

    assert task.status is TaskStatus.failed
    assert task.file_available is False
    assert task.file_path is None
    assert task.error_code == "file_not_available"
    assert task.error_message == FILE_UNAVAILABLE_MESSAGE
    terminal_events = [
        event for event in manager.events()
        if event["type"] in {"download.failed", "download.completed"}
    ]
    assert terminal_events[-1]["data"] == {"file_available": False}
    try:
        manager.file_path(created.task_id)
    except Exception as error:
        assert error.code.value == "file_not_available"
    else:
        raise AssertionError("missing completed file unexpectedly exposed a path")
