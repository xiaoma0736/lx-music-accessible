import threading
import time

from engine.adapter import FakeMusicDLAdapter, SearchPage, SongRecord
from engine.models import SearchResponse, Song
from engine import search_jobs
from engine.search_jobs import SearchJobManager


class ScriptedAdapter(FakeMusicDLAdapter):
    def __init__(self, handlers):
        super().__init__()
        self.handlers = handlers
        self.calls = []
        self.sources_calls = 0
        self.calls_lock = threading.Lock()

    def sources(self):
        self.sources_calls += 1
        return super().sources() + [
            type(super().sources()[0])(
                id="DisabledSource",
                display_name="Disabled Source",
                enabled=False,
            )
        ]

    def search(self, keyword, limit_per_source=5, sources=None):
        with self.calls_lock:
            self.calls.append((keyword, limit_per_source, list(sources or [])))
        source = sources[0]
        return self.handlers[source](keyword, limit_per_source)


def song(source, title):
    return Song(
        song_id=f"{source}:{title}",
        source=source,
        title=title,
        downloadable=True,
    )


def page(source, songs):
    response = SearchResponse(keyword="hello", results={source: songs}, failures=[])
    record = SongRecord(song=songs[0], raw={"title": songs[0].title})
    return SearchPage(response=response, records={songs[0].song_id: record})


def page_with_response_level_failure(success_source, failed_source):
    response = SearchResponse(
        keyword="hello",
        results={
            success_source: [song(success_source, "One")],
            failed_source: [],
        },
        failures=[{
            "source": failed_source,
            "code": "source_search_failed",
            "message": "SourceError: upstream unavailable",
        }],
    )
    success_song = song(success_source, "One")
    record = SongRecord(song=success_song, raw={"title": success_song.title})
    return SearchPage(
        response=response,
        records={success_song.song_id: record},
    )


def wait_for(predicate, timeout=2.0):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if predicate():
            return True
        time.sleep(0.005)
    return False


def test_initial_snapshot_and_single_source_calls_are_isolated():
    release = threading.Event()
    started_count = 0
    both_started = threading.Event()
    started_lock = threading.Lock()

    def mark_started():
        nonlocal started_count
        with started_lock:
            started_count += 1
            if started_count == 2:
                both_started.set()

    def make_handler(source, title):
        def handle(keyword, limit):
            mark_started()
            release.wait(timeout=2)
            return page(source, [song(source, title)])
        return handle

    adapter = ScriptedAdapter({
        "MiguMusicClient": make_handler("MiguMusicClient", "One"),
        "NeteaseMusicClient": make_handler("NeteaseMusicClient", "Two"),
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 2, ["MiguMusicClient", "NeteaseMusicClient"])

    assert both_started.wait(timeout=2)
    assert created.search_job_id
    assert created.state == "running"
    status = manager.get(created.search_job_id)
    assert status.keyword == "hello"
    assert status.state == "running"
    assert status.completed_source_count == 0
    assert status.total_source_count == 2
    assert status.result_count == 0
    assert status.results == {}
    assert [item.source for item in status.sources] == [
        "MiguMusicClient",
        "NeteaseMusicClient",
    ]
    assert [item.status for item in status.sources] == ["searching", "searching"]

    release.set()
    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    snapshot = manager.get(created.search_job_id)
    snapshot.results["MiguMusicClient"][0].title = "Mutated"
    final = manager.get(created.search_job_id)
    assert final.completed_source_count == 2
    assert final.total_source_count == 2
    assert final.result_count == 2
    assert final.results["MiguMusicClient"][0].title == "One"
    assert final.results["NeteaseMusicClient"][0].title == "Two"
    assert final.failures == []
    assert all(item.status == "completed" for item in final.sources)
    assert adapter.calls == [
        ("hello", 2, ["MiguMusicClient"]),
        ("hello", 2, ["NeteaseMusicClient"]),
    ]


def test_failed_source_does_not_affect_other_sources():
    def fail(keyword, limit):
        raise RuntimeError("source unavailable")

    adapter = ScriptedAdapter({
        "MiguMusicClient": lambda keyword, limit: page(
            "MiguMusicClient",
            [song("MiguMusicClient", "One")],
        ),
        "NeteaseMusicClient": fail,
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1, ["MiguMusicClient", "NeteaseMusicClient"])
    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    status = manager.get(created.search_job_id)
    assert status.state == "completed"
    assert status.result_count == 1
    assert status.completed_source_count == 2
    by_source = {item.source: item for item in status.sources}
    assert by_source["MiguMusicClient"].status == "completed"
    assert by_source["MiguMusicClient"].result_count == 1
    assert by_source["NeteaseMusicClient"].status == "failed"
    assert by_source["NeteaseMusicClient"].result_count == 0
    assert by_source["NeteaseMusicClient"].error_message == "RuntimeError: source unavailable"
    assert status.results.keys() == {"MiguMusicClient"}
    assert status.failures == [{
        "source": "NeteaseMusicClient",
        "code": "source_search_failed",
        "message": "RuntimeError: source unavailable",
    }]


def test_post_adapter_failure_marks_own_source_failed_without_blocking_others():
    class ExplodingResults:
        def get(self, source):
            raise RuntimeError("post-adapter extraction failed")

    class ExplodingResponse:
        failures = []
        results = ExplodingResults()

    class ExplodingPage:
        response = ExplodingResponse()

    adapter = ScriptedAdapter({
        "MiguMusicClient": lambda keyword, limit: page(
            "MiguMusicClient",
            [song("MiguMusicClient", "One")],
        ),
        "NeteaseMusicClient": lambda keyword, limit: ExplodingPage(),
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1, ["MiguMusicClient", "NeteaseMusicClient"])

    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    status = manager.get(created.search_job_id)
    by_source = {item.source: item for item in status.sources}
    assert by_source["MiguMusicClient"].status == "completed"
    assert by_source["MiguMusicClient"].result_count == 1
    assert by_source["NeteaseMusicClient"].status == "failed"
    assert by_source["NeteaseMusicClient"].result_count == 0
    assert by_source["NeteaseMusicClient"].error_message == (
        "RuntimeError: post-adapter extraction failed"
    )
    assert status.state == "completed"
    assert status.result_count == 1
    assert status.results.keys() == {"MiguMusicClient"}
    assert status.failures == [{
        "source": "NeteaseMusicClient",
        "code": "source_search_failed",
        "message": "RuntimeError: post-adapter extraction failed",
    }]


def test_adapter_response_level_failure_marks_own_source_failed():
    adapter = ScriptedAdapter({
        "MiguMusicClient": lambda keyword, limit: page_with_response_level_failure(
            "MiguMusicClient",
            "NeteaseMusicClient",
        ),
        "NeteaseMusicClient": lambda keyword, limit: page_with_response_level_failure(
            "MiguMusicClient",
            "NeteaseMusicClient",
        ),
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1, ["MiguMusicClient", "NeteaseMusicClient"])

    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    status = manager.get(created.search_job_id)
    by_source = {item.source: item for item in status.sources}
    assert by_source["MiguMusicClient"].status == "completed"
    assert by_source["MiguMusicClient"].result_count == 1
    assert by_source["NeteaseMusicClient"].status == "failed"
    assert by_source["NeteaseMusicClient"].result_count == 0
    assert by_source["NeteaseMusicClient"].error_message == "SourceError: upstream unavailable"
    assert status.results.keys() == {"MiguMusicClient"}
    assert status.failures == [{
        "source": "NeteaseMusicClient",
        "code": "source_search_failed",
        "message": "SourceError: upstream unavailable",
    }]


def test_queued_sources_run_even_with_single_worker_executor(monkeypatch):
    real_executor = search_jobs.ThreadPoolExecutor

    class SingleWorkerExecutor(real_executor):
        def __init__(self, max_workers=None, *args, **kwargs):
            super().__init__(max_workers=1, *args, **kwargs)

    monkeypatch.setattr(search_jobs, "ThreadPoolExecutor", SingleWorkerExecutor)
    first_finished = threading.Event()
    adapter = ScriptedAdapter({
        "MiguMusicClient": lambda keyword, limit: (
            first_finished.set()
            or page("MiguMusicClient", [song("MiguMusicClient", "One")])
        ),
        "NeteaseMusicClient": lambda keyword, limit: (
            first_finished.wait(timeout=1)
            and time.sleep(0.01) is None
            and page("NeteaseMusicClient", [song("NeteaseMusicClient", "Two")])
        ),
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1, ["MiguMusicClient", "NeteaseMusicClient"])

    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    status = manager.get(created.search_job_id)
    assert [item.status for item in status.sources] == ["completed", "completed"]
    assert status.result_count == 2
    assert adapter.calls == [
        ("hello", 1, ["MiguMusicClient"]),
        ("hello", 1, ["NeteaseMusicClient"]),
    ]


def test_unknown_and_duplicate_sources_are_normalized():
    adapter = ScriptedAdapter({
        "MiguMusicClient": lambda keyword, limit: page(
            "MiguMusicClient",
            [song("MiguMusicClient", "One")],
        ),
    })
    manager = SearchJobManager(adapter)

    created = manager.start(
        "hello",
        1,
        ["MiguMusicClient", "MiguMusicClient"],
        ["MissingSource", "MissingSource"],
    )

    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    status = manager.get(created.search_job_id)
    assert status.total_source_count == 2
    assert status.completed_source_count == 2
    assert [item.source for item in status.sources] == [
        "MiguMusicClient",
        "MissingSource",
    ]
    assert [item.status for item in status.sources] == ["completed", "failed"]
    unknown = status.sources[1]
    assert unknown.error_message == "Requested source is not enabled."
    assert status.failures == [{
        "source": "MissingSource",
        "code": "unknown_source_requested",
        "message": "Requested source is not enabled.",
    }]
    assert adapter.calls == [("hello", 1, ["MiguMusicClient"])]


def test_job_with_only_unknown_sources_is_completed_immediately():
    adapter = ScriptedAdapter({})
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1, [], ["MissingSource"])

    assert created.state == "completed"
    status = manager.get(created.search_job_id)
    assert status.state == "completed"
    assert status.completed_source_count == 1
    assert status.total_source_count == 1
    assert status.result_count == 0
    assert status.results == {}


def test_default_sources_use_only_enabled_sources():
    adapter = ScriptedAdapter({
        "MiguMusicClient": lambda keyword, limit: page(
            "MiguMusicClient",
            [song("MiguMusicClient", "One")],
        ),
        "NeteaseMusicClient": lambda keyword, limit: page(
            "NeteaseMusicClient",
            [song("NeteaseMusicClient", "Two")],
        ),
    })
    manager = SearchJobManager(adapter)

    created = manager.start("hello", 1)

    assert wait_for(lambda: manager.get(created.search_job_id).state == "completed")
    status = manager.get(created.search_job_id)
    assert [item.source for item in status.sources] == [
        "MiguMusicClient",
        "NeteaseMusicClient",
    ]
    assert status.result_count == 2
    assert adapter.sources_calls == 1
    assert adapter.calls == [
        ("hello", 1, ["MiguMusicClient"]),
        ("hello", 1, ["NeteaseMusicClient"]),
    ]


def test_job_snapshot_fields_are_snake_case():
    manager = SearchJobManager(FakeMusicDLAdapter())
    created = manager.start("hello", 1, ["MiguMusicClient"])
    status = manager.get(created.search_job_id)
    assert set(status.model_dump()) == {
        "search_job_id",
        "keyword",
        "state",
        "cancel_requested",
        "sources",
        "results",
        "failures",
        "completed_source_count",
        "total_source_count",
        "result_count",
    }
    assert set(status.model_dump()["sources"][0]) == {
        "source",
        "status",
        "cancel_requested",
        "result_count",
        "error_message",
    }
