import logging
import threading
import time

from fastapi.testclient import TestClient
import pytest

from engine import search_jobs
from engine.adapter import FakeMusicDLAdapter, SearchPage, SongRecord
from engine.app import create_app
from engine.models import SearchResponse, Song, SourceInfo
from engine.search_jobs import SearchJobManager


AUTH = {"X-Engine-Token": "test-token"}
BAD_AUTH = {"X-Engine-Token": "wrong-token"}


class CancellationAdapter(FakeMusicDLAdapter):
    def __init__(self, handlers):
        super().__init__()
        self.handlers = handlers
        self.calls = []
        self.calls_lock = threading.Lock()

    def sources(self):
        return [
            SourceInfo(id="slow", display_name="Slow Source"),
            SourceInfo(id="fast", display_name="Fast Source"),
            SourceInfo(id="failing", display_name="Failing Source"),
        ]

    def search(self, keyword, limit_per_source=5, sources=None):
        requested = sources[0]
        with self.calls_lock:
            self.calls.append(requested)
        return self.handlers[requested](keyword, limit_per_source)


def song(source, title):
    return Song(
        song_id=f"{source}:{title}",
        source=source,
        title=title,
        downloadable=True,
    )


def page(source, title):
    result = song(source, title)
    response = SearchResponse(
        keyword="hello",
        results={source: [result]},
        failures=[],
    )
    return SearchPage(
        response=response,
        records={result.song_id: SongRecord(song=result, raw={})},
    )


def wait_for(predicate, timeout=2.0):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if predicate():
            return True
        time.sleep(0.005)
    return False


def test_cancel_marks_queued_source_cancelled_and_discards_its_work(monkeypatch):
    class DeferredExecutor:
        def __init__(self, max_workers=None, *args, **kwargs):
            pass

        def submit(self, function, *args, **kwargs):
            from concurrent.futures import Future

            return Future()

        def shutdown(self, *args, **kwargs):
            pass

    monkeypatch.setattr(search_jobs, "ThreadPoolExecutor", DeferredExecutor)
    adapter = CancellationAdapter({
        "slow": lambda keyword, limit: page("slow", "Late Song"),
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1, ["slow"])

    status = manager.cancel(created.search_job_id)

    assert status.state == "cancelled"
    assert status.cancel_requested is True
    assert [source.status for source in status.sources] == ["cancelled"]
    assert [source.cancel_requested for source in status.sources] == [True]
    assert status.completed_source_count == 1
    assert status.result_count == 0
    assert status.results == {}
    assert adapter.calls == []


def test_cancelled_queued_future_discards_request_when_it_starts(monkeypatch):
    real_executor = search_jobs.ThreadPoolExecutor
    first_started = threading.Event()
    release_first = threading.Event()

    class SingleWorkerExecutor(real_executor):
        def __init__(self, max_workers=None, *args, **kwargs):
            super().__init__(max_workers=1, *args, **kwargs)

    def search_slow(keyword, limit_per_source):
        del keyword, limit_per_source
        first_started.set()
        release_first.wait(timeout=2)
        return page("slow", "Late Song")

    adapter = CancellationAdapter({
        "slow": search_slow,
        "fast": lambda keyword, limit: page("fast", "Never Started"),
    })
    manager = SearchJobManager(adapter)
    monkeypatch.setattr(search_jobs, "ThreadPoolExecutor", SingleWorkerExecutor)
    created = manager.start("hello", 1, ["slow", "fast"])

    assert first_started.wait(timeout=2)
    status = manager.cancel(created.search_job_id)

    assert status.state == "running"
    assert [(source.status, source.cancel_requested) for source in status.sources] == [
        ("searching", True),
        ("cancelled", True),
    ]

    release_first.set()
    assert wait_for(lambda: manager.get(created.search_job_id).state == "cancelled")
    final = manager.get(created.search_job_id)
    assert adapter.calls == ["slow"]
    assert [source.status for source in final.sources] == ["cancelled", "cancelled"]
    assert final.result_count == 0
    assert final.results == {}
    assert final.failures == []
def test_cancel_discards_late_success_and_failure_from_searching_sources():
    slow_success_release = threading.Event()
    slow_failure_release = threading.Event()
    slow_success_started = threading.Event()
    slow_failure_started = threading.Event()

    def search_slow_success(keyword, limit_per_source):
        del keyword, limit_per_source
        slow_success_started.set()
        slow_success_release.wait(timeout=2)
        return page("slow", "Late Song")

    def search_slow_failure(keyword, limit_per_source):
        del keyword, limit_per_source
        slow_failure_started.set()
        slow_failure_release.wait(timeout=2)
        raise RuntimeError("late source failure")

    adapter = CancellationAdapter({
        "slow": search_slow_success,
        "failing": search_slow_failure,
    })
    manager = SearchJobManager(adapter)
    created = manager.start("hello", 1, ["slow", "failing"])

    assert slow_success_started.wait(timeout=2)
    assert slow_failure_started.wait(timeout=2)

    status = manager.cancel(created.search_job_id)

    assert status.state == "running"
    assert status.cancel_requested is True
    assert [(source.status, source.cancel_requested) for source in status.sources] == [
        ("searching", True),
        ("searching", True),
    ]

    slow_success_release.set()
    slow_failure_release.set()

    assert wait_for(lambda: manager.get(created.search_job_id).state == "cancelled")
    final = manager.get(created.search_job_id)
    assert [source.status for source in final.sources] == ["cancelled", "cancelled"]
    assert [source.cancel_requested for source in final.sources] == [True, True]
    assert final.completed_source_count == 2
    assert final.result_count == 0
    assert final.results == {}
    assert final.failures == []


def test_cancel_preserves_terminal_work_and_cancels_remaining_search():
    running_release = threading.Event()
    running_started = threading.Event()

    def search_running(keyword, limit_per_source):
        del keyword, limit_per_source
        running_started.set()
        running_release.wait(timeout=2)
        return page("slow", "Discarded Song")

    adapter = CancellationAdapter({
        "slow": search_running,
        "fast": lambda keyword, limit: page("fast", "Kept Song"),
        "failing": lambda keyword, limit: (_ for _ in ()).throw(
            RuntimeError("kept source failure")
        ),
    })
    manager = SearchJobManager(adapter)
    created = manager.start("hello", 1, ["slow", "fast", "failing"])

    assert running_started.wait(timeout=2)
    assert wait_for(lambda: {
        source.source: source.status
        for source in manager.get(created.search_job_id).sources
    } == {"slow": "searching", "fast": "completed", "failing": "failed"})

    status = manager.cancel(created.search_job_id)

    assert status.state == "running"
    assert status.result_count == 1
    assert status.results.keys() == {"fast"}
    assert [failure["source"] for failure in status.failures] == ["failing"]

    running_release.set()
    assert wait_for(lambda: manager.get(created.search_job_id).state == "cancelled")
    final = manager.get(created.search_job_id)
    assert [source.status for source in final.sources] == [
        "cancelled",
        "completed",
        "failed",
    ]
    assert final.result_count == 1
    assert final.results["fast"][0].title == "Kept Song"
    assert [failure["source"] for failure in final.failures] == ["failing"]
    assert final.completed_source_count == 3


def test_cancel_after_job_completed_preserves_work_but_reports_cancelled():
    adapter = CancellationAdapter({
        "fast": lambda keyword, limit: page("fast", "Completed Song"),
    })
    manager = SearchJobManager(adapter)
    created = manager.start("hello", 1, ["fast"])

    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")

    status = manager.cancel(created.search_job_id)

    assert status.state == "cancelled"
    assert status.cancel_requested is True
    assert [source.status for source in status.sources] == ["completed"]
    assert status.result_count == 1
    assert status.results["fast"][0].title == "Completed Song"


def test_cancel_missing_job_raises_existing_not_found_key_error():
    manager = SearchJobManager(CancellationAdapter({}))

    with pytest.raises(KeyError):
        manager.cancel("missing-job")


def test_cancel_endpoint_is_authenticated_and_returns_accepted_status(tmp_path):
    release = threading.Event()
    started = threading.Event()

    def search(keyword, limit_per_source):
        del keyword, limit_per_source
        started.set()
        release.wait(timeout=2)
        return page("slow", "Late Song")

    adapter = CancellationAdapter({"slow": search})
    app = create_app(
        adapter=adapter,
        token="test-token",
        download_dir=tmp_path / "downloads",
    )

    with TestClient(app) as client:
        created_response = client.post(
            "/search-jobs",
            json={"keyword": "hello", "limit_per_source": 1, "sources": ["slow"]},
            headers=AUTH,
        )
        assert created_response.status_code == 202
        search_job_id = created_response.json()["search_job_id"]
        assert wait_for(lambda: started.wait(timeout=0))

        for response in (
            client.post(f"/search-jobs/{search_job_id}/cancel"),
            client.post(
                f"/search-jobs/{search_job_id}/cancel",
                headers=BAD_AUTH,
            ),
        ):
            assert response.status_code == 401
            assert response.json()["detail"]["code"] == "unauthorized"

        response = client.post(
            f"/search-jobs/{search_job_id}/cancel",
            headers=AUTH,
        )

        assert response.status_code == 202
        payload = response.json()
        assert payload["state"] == "running"
        assert payload["cancel_requested"] is True
        assert payload["sources"][0]["status"] == "searching"
        assert payload["sources"][0]["cancel_requested"] is True

        release.set()
        assert wait_for(lambda: client.get(
            f"/search-jobs/{search_job_id}",
            headers=AUTH,
        ).json()["state"] == "cancelled")

        missing = client.post("/search-jobs/missing/cancel", headers=AUTH)
        assert missing.status_code == 404
        assert missing.json()["detail"]["code"] == "not_found"


class EventRecorder(logging.Handler):
    def __init__(self):
        super().__init__()
        self.events = []

    def emit(self, record):
        self.events.append(record.event)


def test_cancel_request_is_logged_before_immediate_terminal_finish(monkeypatch):
    class DeferredExecutor:
        def __init__(self, max_workers=None, *args, **kwargs):
            pass

        def submit(self, function, *args, **kwargs):
            from concurrent.futures import Future

            return Future()

        def shutdown(self, *args, **kwargs):
            pass

    monkeypatch.setattr(search_jobs, "ThreadPoolExecutor", DeferredExecutor)
    logger = logging.getLogger("musicdl.test.cancel-event-order")
    recorder = EventRecorder()
    logger.handlers = [recorder]
    logger.setLevel(logging.INFO)
    logger.propagate = False
    adapter = CancellationAdapter({"slow": lambda keyword, limit: page("slow", "Song")})
    manager = SearchJobManager(adapter, event_logger=logger)

    created = manager.start("hello", 1, ["slow"])
    manager.cancel(created.search_job_id)

    assert recorder.events == [
        "search.job_created",
        "search.job_cancel_requested",
        "search.job_finished",
    ]
