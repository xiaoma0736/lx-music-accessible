from pathlib import Path

from engine.musicdl_adapter import MusicDLAdapter


class RecordingClient:
    def __init__(self, source, searches):
        self.source = source
        self._searches = searches

    def search(self, keyword, **kwargs):
        self._searches.append(self.source)
        return {self.source: []}


def create_adapter(tmp_path, searches):
    return MusicDLAdapter(
        enabled_sources=["MiguMusicClient", "NeteaseMusicClient"],
        work_dir=tmp_path,
        client_factory=lambda source, work_dir, search_size: RecordingClient(
            source,
            searches,
        ),
    )


def test_real_adapter_searches_only_requested_enabled_sources(tmp_path: Path):
    searches = []
    adapter = create_adapter(tmp_path, searches)

    page = adapter.search(
        "hello",
        sources=["NeteaseMusicClient", "QQMusicClient", "NeteaseMusicClient"],
    )

    assert searches == ["NeteaseMusicClient"]
    assert list(page.response.results) == ["NeteaseMusicClient"]
    assert page.response.failures == []


def test_real_adapter_defaults_empty_or_missing_selection_to_enabled_sources(tmp_path: Path):
    searches = []
    adapter = create_adapter(tmp_path, searches)

    page = adapter.search("hello")

    assert searches == ["MiguMusicClient", "NeteaseMusicClient"]
    assert list(page.response.results) == ["MiguMusicClient", "NeteaseMusicClient"]


def test_real_adapter_searches_no_sources_for_explicit_empty_selection(tmp_path: Path):
    searches = []
    adapter = create_adapter(tmp_path, searches)

    page = adapter.search("hello", sources=[])

    assert searches == []
    assert page.response.results == {}
    assert page.response.failures == []
