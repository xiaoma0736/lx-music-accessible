import logging
import threading
import time
from pathlib import Path

from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

AUTH = {
    "X-Engine-Token": "test-token",
    "Authorization": "Bearer authorization-secret",
    "Cookie": "session=cookie-secret",
}


class CapturingHandler(logging.Handler):
    def __init__(self):
        super().__init__()
        self.records = []
        self._records_lock = threading.Lock()

    def emit(self, record):
        with self._records_lock:
            self.records.append(record)

    @property
    def events(self):
        return [record.event for record in self.records]

    def text(self):
        return "\n".join(self.format(record) for record in self.records)


def make_logger(name):
    logger = logging.getLogger(name)
    for handler in list(logger.handlers):
        logger.removeHandler(handler)
    handler = CapturingHandler()
    logger.addHandler(handler)
    logger.setLevel(logging.INFO)
    logger.propagate = False
    return logger, handler


def wait_for(predicate, timeout=2.0):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if predicate():
            return True
        time.sleep(0.01)
    return False


def test_app_emits_required_safe_lifecycle_events(tmp_path, monkeypatch):
    logger, handler = make_logger("musicdl.test.app.events")
    monkeypatch.delenv("ENGINE_DOWNLOAD_DIR", raising=False)
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
        event_logger=logger,
    )
    with TestClient(app) as client:
        search = client.post(
            "/search-jobs",
            json={"keyword": "song keyword secret", "limit_per_source": 1, "sources": ["MiguMusicClient"]},
            headers=AUTH,
        ).json()
        assert wait_for(lambda: client.get(f"/search-jobs/{search['search_job_id']}", headers=AUTH).json()["state"] == "completed")
        client.post(f"/search-jobs/{search['search_job_id']}/cancel", headers=AUTH)

        song = client.post("/search", json={"keyword": "hello"}, headers={"X-Engine-Token": "test-token"}).json()["results"]["MiguMusicClient"][0]
        download = client.post("/downloads", json={"song_id": song["song_id"]}, headers={"X-Engine-Token": "test-token"}).json()
        for _ in range(100):
            task = client.get(f"/downloads/{download['task_id']}", headers={"X-Engine-Token": "test-token"}).json()
            if task["status"] in {"completed", "failed"}:
                break

        client.get("/diagnostics", headers=AUTH)
        client.put(
            "/settings",
            headers=AUTH,
            json={
                "enabled_sources": ["MiguMusicClient"],
                "download_dir": str(tmp_path / "new-downloads"),
                "max_concurrent_downloads": 2,
                "request_timeout_seconds": 30,
            },
        )

    for event in [
        "engine.started",
        "search.job_created",
        "search.job_finished",
        "download.task_created",
        "download.task_finished",
        "diagnostics.requested",
        "settings.updated",
    ]:
        assert event in handler.events
    text = handler.text()
    assert "search.job_cancel_requested" in handler.events
    for secret in [
        "test-token",
        "authorization-secret",
        "cookie-secret",
        "song keyword secret",
        "Fake Song",
        "https://example.invalid/fake.mp3",
    ]:
        assert secret not in text
    assert "download_dir=" in text


def test_download_directory_fallback_is_logged_when_no_directory_was_configured(tmp_path, monkeypatch):
    logger, handler = make_logger("musicdl.test.fallback")
    monkeypatch.delenv("ENGINE_DOWNLOAD_DIR", raising=False)
    monkeypatch.chdir(tmp_path)

    create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=None,
        event_logger=logger,
    )

    assert handler.events == [
        "engine.download_directory_fallback",
        "engine.started",
    ]
    fallback = handler.records[0]
    assert str(Path("downloads").resolve()) in handler.text()


def test_search_job_events_contain_only_identifiers_counts_and_state(tmp_path):
    logger, handler = make_logger("musicdl.test.search.events")
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
        event_logger=logger,
    )
    with TestClient(app) as client:
        headers = {"X-Engine-Token": "test-token"}
        created = client.post(
            "/search-jobs",
            json={"keyword": "private-keyword", "limit_per_source": 1, "sources": ["MiguMusicClient"]},
            headers=headers,
        ).json()
        assert wait_for(lambda: client.get(f"/search-jobs/{created['search_job_id']}", headers=headers).json()["state"] == "completed")
        client.post(f"/search-jobs/{created['search_job_id']}/cancel", headers=headers)

    created_records = [record for record in handler.records if record.event == "search.job_created"]
    finished = [record for record in handler.records if record.event == "search.job_finished"]
    cancel = [record for record in handler.records if record.event == "search.job_cancel_requested"]
    assert len(created_records) == 1
    assert len(finished) == 1
    assert len(cancel) == 1
    assert created_records[0].search_job_id == created["search_job_id"]
    assert finished[0].search_job_id == created["search_job_id"]
    assert cancel[0].search_job_id == created["search_job_id"]
    assert handler.text().count("private-keyword") == 0
