from pathlib import Path

from fastapi.testclient import TestClient

from engine.app import create_app
from engine.models import SourceInfo, SearchResponse


class CookieAdapter:
    """Offline adapter shaped like the runtime adapter for cookie transfer tests."""

    def __init__(self):
        self.cookies = {}

    def sources(self):
        return [
            SourceInfo(
                id="QQMusicClient",
                display_name="QQ音乐",
                enabled=True,
                requires_cookie=True,
            )
        ]

    def update_source_cookies(self, cookies):
        self.cookies = dict(cookies)

    def search(self, keyword, limit_per_source=5, sources=None):
        # The value is used only to prove that it is not echoed; this fake never sends it in a response.
        response = SearchResponse(keyword=keyword, results={}, failures=[])
        response.results["QQMusicClient"] = []
        return response

    def get_record(self, song_id):
        raise KeyError(song_id)

    def start_download(self, record, task_id, download_dir):
        raise NotImplementedError


def make_client(tmp_path, adapter, event_logger=None):
    app = create_app(
        adapter=adapter,
        token="test-token",
        download_dir=tmp_path / "downloads",
        event_logger=event_logger,
    )
    return TestClient(app)


def test_source_cookie_route_requires_authentication(tmp_path):
    with make_client(tmp_path, CookieAdapter()) as client:
        response = client.put(
            "/runtime/source-cookies",
            json={"cookies": {"QQMusicClient": "synthetic-cookie-not-secret"}},
        )

    assert response.status_code == 401
    assert "synthetic-cookie-not-secret" not in response.text


def test_source_cookie_route_accepts_mapping_without_echoing_values(tmp_path):
    adapter = CookieAdapter()
    with make_client(tmp_path, adapter) as client:
        response = client.put(
            "/runtime/source-cookies",
            headers={"X-Engine-Token": "test-token"},
            json={"cookies": {"QQMusicClient": "synthetic-cookie-not-secret"}},
        )
        diagnostics = client.get("/diagnostics", headers={"X-Engine-Token": "test-token"})

    assert response.status_code == 204
    assert response.text == ""
    assert adapter.cookies == {"QQMusicClient": "synthetic-cookie-not-secret"}
    assert diagnostics.json()["cookie_source_count"] == 1
    assert "synthetic-cookie-not-secret" not in diagnostics.text


def test_source_cookie_route_rejects_unknown_source_without_echoing_value(tmp_path):
    adapter = CookieAdapter()
    with make_client(tmp_path, adapter) as client:
        response = client.put(
            "/runtime/source-cookies",
            headers={"X-Engine-Token": "test-token"},
            json={"cookies": {"UnknownClient": "synthetic-cookie-not-secret"}},
        )

    assert response.status_code == 422
    assert response.json()["detail"]["code"] == "invalid_request"
    assert "synthetic-cookie-not-secret" not in response.text
    assert adapter.cookies == {}


def test_source_cookie_route_rejects_malformed_contract_without_echoing_value(tmp_path):
    adapter = CookieAdapter()
    with make_client(tmp_path, adapter) as client:
        response = client.put(
            "/runtime/source-cookies",
            headers={"X-Engine-Token": "test-token"},
            json={"cookies": {"QQMusicClient": {"value": "synthetic-cookie-not-secret"}}},
        )

    assert response.status_code == 422
    assert response.json()["detail"]["code"] == "invalid_request"
    assert "synthetic-cookie-not-secret" not in response.text
    assert adapter.cookies == {}


def test_source_cookie_update_logs_count_only(tmp_path):
    from test_event_logging import make_logger

    logger, handler = make_logger("musicdl.test.source-cookies")
    with make_client(tmp_path, CookieAdapter(), event_logger=logger) as client:
        client.put(
            "/runtime/source-cookies",
            headers={"X-Engine-Token": "test-token"},
            json={"cookies": {"QQMusicClient": "synthetic-cookie-not-secret"}},
        )

    event = next(record for record in handler.records if record.event == "runtime.source_cookies_updated")
    assert event.cookie_source_count == 1
    assert "synthetic-cookie-not-secret" not in handler.text()
    assert "synthetic-cookie-not-secret" not in event.__dict__
