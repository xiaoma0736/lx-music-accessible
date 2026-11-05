from pathlib import Path

from engine.musicdl_adapter import MusicDLAdapter, song_record_from_songinfo


def test_song_record_conversion_normalizes_musicdl_fields(tmp_path: Path):
    from musicdl.modules.utils.data import SongInfo

    song = SongInfo(
        source="NeteaseMusicClient",
        song_name="Fake Song",
        singers="Artist One; Artist Two",
        album="Fake Album",
        ext="mp3",
        file_size_bytes=2048,
        duration_s=200,
        bitrate=320,
        cover_url="https://example.invalid/cover.jpg",
        download_url="https://example.invalid/song.mp3",
        download_url_status={"ok": True},
        identifier="upstream-id",
    )
    record = song_record_from_songinfo(song)
    assert record.song.title == "Fake Song"
    assert record.song.artists == ["Artist One", "Artist Two"]
    assert record.song.ext == ".mp3"
    assert record.song.downloadable
    assert record.raw["title"] == "Fake Song"
    assert record.raw["artists"] == ["Artist One", "Artist Two"]


class SuccessfulClient:
    source = "NeteaseMusicClient"

    def search(self, keyword, **kwargs):
        from musicdl.modules.utils.data import SongInfo

        song = SongInfo(
            source=self.source,
            song_name="Client Song",
            singers="Client Artist",
            ext="mp3",
            download_url="https://example.invalid/client.mp3",
            download_url_status={"ok": True},
            identifier="client-id",
        )
        return {self.source: [song]}


class FailingClient:
    source = "QQMusicClient"

    def search(self, keyword, **kwargs):
        raise RuntimeError("source blocked")


def test_real_adapter_isolates_source_failures(tmp_path: Path):
    def factory(source, work_dir, search_size):
        if source == "NeteaseMusicClient":
            return SuccessfulClient()
        return FailingClient()

    adapter = MusicDLAdapter(
        enabled_sources=["NeteaseMusicClient", "QQMusicClient"],
        work_dir=tmp_path,
        client_factory=factory,
    )
    page = adapter.search("hello")
    assert page.response.results["NeteaseMusicClient"][0].title == "Client Song"
    assert page.response.failures[0]["source"] == "QQMusicClient"
    assert page.response.failures[0]["code"] == "source_search_failed"
    song_id = page.response.results["NeteaseMusicClient"][0].song_id
    assert adapter.get_record(song_id).song.source == "NeteaseMusicClient"


class RecordingLimitClient:
    source = "NeteaseMusicClient"

    def __init__(self):
        self.searches = []

    def search(self, keyword, **kwargs):
        self.searches.append((keyword, kwargs))
        return {self.source: []}


def test_real_adapter_honors_custom_limit_for_cached_client(tmp_path: Path):
    clients = []

    def factory(source, work_dir, search_size):
        client = RecordingLimitClient()
        clients.append((search_size, client))
        return client

    adapter = MusicDLAdapter(
        enabled_sources=["NeteaseMusicClient"],
        work_dir=tmp_path,
        client_factory=factory,
    )

    adapter.search("first", 7)
    adapter.search("second", 11)

    assert [search_size for search_size, client in clients] == [7, 11]
    assert clients[0][1].searches == [("first", {})]
    assert clients[1][1].searches == [("second", {})]


def test_real_adapter_lists_default_sources(tmp_path: Path):
    adapter = MusicDLAdapter(work_dir=tmp_path)
    assert [source.id for source in adapter.sources()] == [
        "MiguMusicClient",
        "NeteaseMusicClient",
        "QQMusicClient",
        "KuwoMusicClient",
        "QianqianMusicClient",
    ]
