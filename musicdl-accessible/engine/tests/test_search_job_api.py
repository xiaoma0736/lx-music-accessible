import threading
from dataclasses import dataclass

from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter, SearchPage
from engine.app import create_app
from engine.models import (
    SearchJobCreated,
    SearchJobSourceState,
    SearchJobSourceStatus,
    SearchJobState,
    SearchJobStatus,
    SearchResponse,
    Song,
    SourceInfo,
)
from engine.search_jobs import SearchJobManager


AUTH = {"X-Engine-Token": "test-token"}
BAD_AUTH = {"X-Engine-Token": "wrong-token"}


def song(source, title):
    return Song(
        song_id=f"{source}:{title.lower()}",
        source=source,
        title=title,
        downloadable=True,
    )


def page(source, songs):
    return SearchPage(
        response=SearchResponse(keyword="hello", results={source: songs}, failures=[]),
        records={},
    )


@dataclass
class JobAdapter(FakeMusicDLAdapter):
    handlers: dict
    calls: list

    def __init__(self, handlers):
        super().__init__()
        self.handlers = handlers
        self.calls = []
        self.calls_lock = threading.Lock()

    def sources(self):
        return [
            SourceInfo(id="good", display_name="Good Source"),
            SourceInfo(id="bad", display_name="Bad Source"),
        ]

    def search(self, keyword, limit_per_source=5, sources=None):
        requested = list(sources or [])
        with self.calls_lock:
            self.calls.append((keyword, limit_per_source, requested))
        return self.handlers[requested[0]](keyword, limit_per_source)


def search_job_client(tmp_path, adapter, manager=None):
    app = create_app(
        adapter=adapter,
        token="test-token",
        download_dir=tmp_path / "downloads",
        search_job_manager=manager,
    )
    return TestClient(app)


def poll_job(client, search_job_id, timeout=2.0):
    import time

    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        response = client.get(f"/search-jobs/{search_job_id}", headers=AUTH)
        assert response.status_code == 200
        status = response.json()
        if status["state"] == "completed":
            return status
        time.sleep(0.01)
    raise AssertionError("search job did not complete within timeout")


def test_search_job_endpoints_require_engine_token(tmp_path):
    manager = SearchJobManager(FakeMusicDLAdapter())
    with search_job_client(tmp_path, FakeMusicDLAdapter(), manager) as client:
        for response in (
            client.post("/search-jobs", json={"keyword": "hello"}),
            client.post(
                "/search-jobs",
                json={"keyword": "hello"},
                headers=BAD_AUTH,
            ),
            client.get("/search-jobs/missing"),
            client.get("/search-jobs/missing", headers=BAD_AUTH),
        ):
            assert response.status_code == 401
            assert response.json()["detail"]["code"] == "unauthorized"


def test_create_and_poll_search_job_with_unknown_source_isolated(tmp_path):
    release_event = threading.Event()

    def search_good(keyword, limit_per_source):
        release_event.wait(timeout=2)
        return page("good", [song("good", "Good Song")])

    adapter = JobAdapter({"good": search_good})
    with search_job_client(tmp_path, adapter) as client:
        response = client.post(
            "/search-jobs",
            json={
                "keyword": "hello",
                "limit_per_source": 3,
                "sources": ["good", "unknown"],
            },
            headers=AUTH,
        )

        assert response.status_code == 202
        created = response.json()
        assert set(created) == {"search_job_id", "state"}
        assert created == {
            "search_job_id": created["search_job_id"],
            "state": "running",
        }

        first_status = client.get(
            f"/search-jobs/{created['search_job_id']}",
            headers=AUTH,
        ).json()
        assert first_status["state"] == "running"
        assert first_status["completed_source_count"] == 1

        release_event.set()
        completed = poll_job(client, created["search_job_id"])

    assert adapter.calls == [("hello", 3, ["good"])]
    assert completed["search_job_id"] == created["search_job_id"]
    assert completed["keyword"] == "hello"
    assert completed["total_source_count"] == 2
    assert completed["completed_source_count"] == 2
    assert [(item["source"], item["status"]) for item in completed["sources"]] == [
        ("good", "completed"),
        ("unknown", "failed"),
    ]
    assert completed["results"]["good"][0]["title"] == "Good Song"
    assert completed["failures"] == [{
        "source": "unknown",
        "code": "unknown_source_requested",
        "message": "Requested source is not enabled.",
    }]


def test_completed_snapshot_isolates_source_failures(tmp_path):
    def search_good(keyword, limit_per_source):
        del keyword, limit_per_source
        return page("good", [song("good", "Good Song")])

    def search_bad(keyword, limit_per_source):
        del keyword, limit_per_source
        raise RuntimeError("beta unavailable")

    adapter = JobAdapter({"good": search_good, "bad": search_bad})
    with search_job_client(tmp_path, adapter) as client:
        response = client.post(
            "/search-jobs",
            json={
                "keyword": "hello",
                "limit_per_source": 2,
                "sources": ["good", "bad", "unknown"],
            },
            headers=AUTH,
        )
        assert response.status_code == 202
        status = poll_job(client, response.json()["search_job_id"])

    assert sorted(adapter.calls) == sorted([
        ("hello", 2, ["good"]),
        ("hello", 2, ["bad"]),
    ])
    assert status["state"] == "completed"
    assert status["result_count"] == 1
    assert status["completed_source_count"] == 3
    assert status["total_source_count"] == 3
    assert [(item["source"], item["status"]) for item in status["sources"]] == [
        ("good", "completed"),
        ("bad", "failed"),
        ("unknown", "failed"),
    ]
    assert status["results"]["good"][0]["song_id"] == "good:good song"
    assert sorted(item["source"] for item in status["failures"]) == ["bad", "unknown"]
    assert len(status["failures"]) == 2
    failures_by_source = {item["source"]: item for item in status["failures"]}
    bad_failure = failures_by_source["bad"]
    unknown_failure = failures_by_source["unknown"]
    assert bad_failure["code"] == "source_search_failed"
    assert bad_failure["message"] == "RuntimeError: beta unavailable"
    assert unknown_failure["code"] == "unknown_source_requested"
    assert unknown_failure["message"] == "Requested source is not enabled."


def test_missing_search_job_returns_not_found(tmp_path):
    with search_job_client(tmp_path, FakeMusicDLAdapter()) as client:
        response = client.get("/search-jobs/missing", headers=AUTH)

    assert response.status_code == 404
    assert response.json()["detail"]["code"] == "not_found"


def test_injected_manager_is_used_for_api_requests(tmp_path):
    created = SearchJobCreated(
        search_job_id="injected-job",
        state=SearchJobState.running,
    )
    statuses = [
        SearchJobStatus(
            search_job_id="injected-job",
            keyword="hello",
            state=SearchJobState.running,
            sources=[
                SearchJobSourceStatus(
                    source="good",
                    status=SearchJobSourceState.searching,
                )
            ],
        ),
        SearchJobStatus(
            search_job_id="injected-job",
            keyword="hello",
            state=SearchJobState.completed,
            sources=[
                SearchJobSourceStatus(
                    source="good",
                    status=SearchJobSourceState.completed,
                    result_count=1,
                )
            ],
            results={"good": [song("good", "Good Song")]},
            failures=[],
            completed_source_count=1,
            total_source_count=1,
            result_count=1,
        ),
    ]

    class InjectedManager(SearchJobManager):
        def __init__(self):
            self.start_calls = []
            self.get_calls = []

        def start(self, keyword, limit_per_source, sources=None, unknown_sources=None):
            self.start_calls.append((keyword, limit_per_source, sources, unknown_sources))
            return created

        def get(self, search_job_id):
            self.get_calls.append(search_job_id)
            return statuses[len(self.get_calls) - 1]

    manager = InjectedManager()
    injected_adapter = JobAdapter({"good": lambda keyword, limit: page("good", [])})
    with search_job_client(tmp_path, injected_adapter, manager) as client:
        response = client.post(
            "/search-jobs",
            json={"keyword": "hello", "limit_per_source": 4, "sources": ["good"]},
            headers=AUTH,
        )
        assert response.status_code == 202
        assert response.json() == {
            "search_job_id": "injected-job",
            "state": "running",
        }

        running = client.get("/search-jobs/injected-job", headers=AUTH)
        completed = client.get("/search-jobs/injected-job", headers=AUTH)

    assert running.status_code == 200
    assert completed.status_code == 200
    assert running.json()["state"] == "running"
    assert completed.json()["state"] == "completed"
    assert manager.start_calls == [("hello", 4, ["good"], [])]
    assert manager.get_calls == ["injected-job", "injected-job"]
