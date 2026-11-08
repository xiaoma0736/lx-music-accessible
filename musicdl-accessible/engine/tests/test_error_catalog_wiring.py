import time
from pathlib import Path

from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter, SearchPage, SongRecord
from engine.app import create_app
from engine.error_catalog import ErrorCategory
from engine.models import DownloadRequest, SearchResponse, Song, TaskStatus
from engine.musicdl_adapter import MusicDLAdapter
from engine.search_jobs import SearchJobManager
from engine.tasks import TaskManager


AUTH = {"X-Engine-Token": "test-token"}


class FailingHandle:
    def __init__(self, failure: str):
        self.snapshot_failure = failure
        self.finished = False

    def poll(self):
        self.finished = True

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
        return self.snapshot_failure

    def cancel(self):
        pass


class DownloadAdapter:
    def __init__(self, failure: str):
        self.failure = failure
        self.song = Song(
            song_id="download-failure",
            source="MiguMusicClient",
            title="Failure Test",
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
        return FailingHandle(self.failure)


def test_adapter_search_failure_is_isolated_normalized_and_private() -> None:
    class ConnectClient:
        def search(self, keyword):
            raise RuntimeError(
                "ConnectError: https://user:proxy-secret@example.invalid/music?token=search-secret"
            )

    class EmptyClient:
        def search(self, keyword):
            return {}

    adapter = MusicDLAdapter(
        enabled_sources=["good", "empty", "bad"],
        client_factory=lambda source, work_dir, limit: {
            "good": EmptyClient(),
            "empty": EmptyClient(),
            "bad": ConnectClient(),
        }[source],
    )

    page = adapter.search("hello", 1, ["good", "empty", "bad"])

    assert page.response.results == {"good": [], "empty": [], "bad": []}
    assert len(page.response.failures) == 1
    failure = page.response.failures[0]
    assert failure["source"] == "bad"
    assert failure["code"] == ErrorCategory.network_unavailable.value
    assert failure["message"] == "网络连接不可用。请检查网络或代理设置后重试。"
    assert "proxy-secret" not in str(page.response.failures)
    assert "search-secret" not in str(page.response.failures)


def test_search_job_normalizes_failure_and_keeps_no_results_non_failure() -> None:
    class JobAdapter:
        def sources(self):
            return [
                type("Source", (), {"id": "good", "enabled": True})(),
                type("Source", (), {"id": "timeout", "enabled": True})(),
                type("Source", (), {"id": "empty", "enabled": True})(),
            ]

        def search(self, keyword, limit_per_source=5, sources=None):
            source = sources[0]
            if source == "timeout":
                raise TimeoutError("ConnectError: connection timed out token=secret")
            return type(
                "Page",
                (),
                {
                    "response": SearchResponse(keyword=keyword, results={source: []}, failures=[]),
                    "records": {},
                },
            )()

    manager = SearchJobManager(JobAdapter())
    created = manager.start("hello", 1, ["good", "timeout", "empty"])

    deadline = time.monotonic() + 2
    while time.monotonic() < deadline:
        if manager.get(created.search_job_id).state == "completed":
            break
        time.sleep(0.01)
    status = manager.get(created.search_job_id)

    assert status.state == "completed"
    assert status.result_count == 0
    by_source = {source.source: source for source in status.sources}
    assert by_source["good"].status.value == "completed"
    assert by_source["empty"].status.value == "completed"
    assert by_source["timeout"].status.value == "failed"
    assert by_source["timeout"].error_message == "网络连接不可用。请检查网络或代理设置后重试。"
    assert status.failures == [{
        "source": "timeout",
        "code": "network_unavailable",
        "message": "网络连接不可用。请检查网络或代理设置后重试。",
    }]
    assert "secret" not in str(status.failures)


def test_api_normalizes_raw_response_search_failures(tmp_path: Path) -> None:
    class RawFailureAdapter(FakeMusicDLAdapter):
        def sources(self):
            return [type("Source", (), {"id": "selected", "enabled": True})()]

        def search(self, keyword, limit_per_source=5, sources=None):
            response = SearchResponse(
                keyword=keyword,
                results={"selected": []},
                failures=[{
                    "source": "selected",
                    "code": "source_search_failed",
                    "message": "ConnectError: https://user:secret@example.invalid",
                }],
            )
            return SearchPage(response=response, records={})

    app = create_app(
        adapter=RawFailureAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as client:
        body = client.post(
            "/search",
            json={"keyword": "hello", "sources": ["selected"]},
            headers=AUTH,
        ).json()

    assert body["failures"] == [{
        "source": "selected",
        "code": "network_unavailable",
        "message": "网络连接不可用。请检查网络或代理设置后重试。",
    }]
    assert "secret" not in str(body["failures"])


def test_download_failure_and_event_use_catalog_without_raw_secret(tmp_path: Path) -> None:
    adapter = DownloadAdapter(
        "OSError: [Errno 28] No space left on device password=proxy-secret"
    )
    manager = TaskManager(adapter, tmp_path)
    created = manager.create(DownloadRequest(song_id="download-failure"))

    deadline = time.monotonic() + 2
    task = manager.get(created.task_id)
    while time.monotonic() < deadline and task.status != TaskStatus.failed:
        manager.poll_once()
        task = manager.get(created.task_id)
        time.sleep(0.01)

    assert task.status is TaskStatus.failed
    assert task.error_code == "disk_space_low"
    assert task.error_message == "磁盘空间不足。请清理下载目录所在磁盘。"
    failed_events = [event for event in manager.events() if event["type"] == "download.failed"]
    assert failed_events[-1]["data"] == {
        "error_code": "disk_space_low",
        "message": "磁盘空间不足。请清理下载目录所在磁盘。",
    }
    assert "proxy-secret" not in task.error_message
    assert "OSError" not in task.error_message


def test_search_job_honors_stable_no_result_code_as_completed() -> None:
    class NoResultAdapter:
        def sources(self):
            return [type("Source", (), {"id": "source", "enabled": True})()]

        def search(self, keyword, limit_per_source=5, sources=None):
            source = sources[0]
            return type(
                "Page",
                (),
                {
                    "response": SearchResponse(
                        keyword=keyword,
                        results={source: []},
                        failures=[{
                            "source": source,
                            "code": "source_no_results",
                            "message": "upstream reported no matches",
                        }],
                    ),
                    "records": {},
                },
            )()

    manager = SearchJobManager(NoResultAdapter())
    created = manager.start("hello", 1, ["source"])

    deadline = time.monotonic() + 2
    while time.monotonic() < deadline:
        if manager.get(created.search_job_id).state == "completed":
            break
        time.sleep(0.01)
    status = manager.get(created.search_job_id)

    assert status.state == "completed"
    assert status.sources[0].status.value == "completed"
    assert status.failures == []


def test_api_preserves_stable_catalog_code_from_adapter() -> None:
    class StableFailureAdapter(FakeMusicDLAdapter):
        def sources(self):
            return [type("Source", (), {"id": "selected", "enabled": True})()]

        def search(self, keyword, limit_per_source=5, sources=None):
            response = SearchResponse(
                keyword=keyword,
                results={"selected": []},
                failures=[{
                    "source": "selected",
                    "code": "network_unavailable",
                    "message": "socket detail token=secret",
                }],
            )
            return SearchPage(response=response, records={})

    app = create_app(
        adapter=StableFailureAdapter(),
        token="test-token",
        download_dir=Path("unused"),
    )
    with TestClient(app) as client:
        body = client.post(
            "/search",
            json={"keyword": "hello", "sources": ["selected"]},
            headers=AUTH,
        ).json()

    assert body["failures"] == [{
        "source": "selected",
        "code": "network_unavailable",
        "message": "网络连接不可用。请检查网络或代理设置后重试。",
    }]
    assert "secret" not in str(body["failures"])
