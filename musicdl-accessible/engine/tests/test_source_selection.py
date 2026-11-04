from fastapi.testclient import TestClient

from engine.adapter import SearchPage
from engine.app import create_app
from engine.models import SearchRequest, SearchResponse, SourceInfo


class RecordingSearchAdapter:
    def __init__(self):
        self.search_calls = []

    def sources(self):
        return [
            SourceInfo(id="enabled-one", display_name="One", enabled=True),
            SourceInfo(id="disabled-one", display_name="Disabled", enabled=False),
        ]

    def search(self, keyword, limit_per_source=5, sources=None):
        self.search_calls.append((keyword, limit_per_source, sources))
        results = {source: [] for source in (sources or [])}
        return SearchPage(response=SearchResponse(keyword=keyword, results=results), records={})

    def get_record(self, song_id):
        raise KeyError(song_id)

    def start_download(self, record, task_id, download_dir):
        raise NotImplementedError


def create_recording_client(adapter):
    app = create_app(adapter=adapter, token="test-token")
    return TestClient(app), {"X-Engine-Token": "test-token"}


def test_search_request_accepts_optional_sources():
    request = SearchRequest(keyword="hello", sources=["MiguMusicClient"])
    assert request.sources == ["MiguMusicClient"]
    assert SearchRequest(keyword="hello").sources is None


def test_search_sends_resolved_enabled_sources_to_adapter():
    adapter = RecordingSearchAdapter()
    client, headers = create_recording_client(adapter)

    response = client.post(
        "/search",
        json={"keyword": "hello", "sources": ["enabled-one", "unknown"]},
        headers=headers,
    )

    assert response.status_code == 200
    assert adapter.search_calls == [("hello", 5, ["enabled-one"])]
    assert response.json()["results"] == {"enabled-one": []}
    failure = response.json()["failures"][0]
    assert failure["source"] == "unknown"
    assert failure["code"] == "unknown_source_requested"


def test_search_preserves_enabled_source_behavior_for_missing_or_empty_sources():
    adapter = RecordingSearchAdapter()
    client, headers = create_recording_client(adapter)

    missing = client.post("/search", json={"keyword": "one"}, headers=headers)
    empty = client.post("/search", json={"keyword": "two", "sources": []}, headers=headers)

    assert missing.status_code == empty.status_code == 200
    assert adapter.search_calls == [
        ("one", 5, None),
        ("two", 5, None),
    ]
