from pathlib import Path

from engine.musicdl_adapter import MusicDLAdapter


class RecordingClient:
    def __init__(self, cookie):
        self.cookie = cookie
        self.searched = False

    def search(self, keyword, **kwargs):
        self.searched = True
        return {"QQMusicClient": []}


def adapter_with_recording_clients(tmp_path):
    created = []

    def factory(source, work_dir, search_size, cookie=None):
        client = RecordingClient(cookie)
        created.append(client)
        return client

    adapter = MusicDLAdapter(
        enabled_sources=["QQMusicClient"],
        work_dir=tmp_path,
        client_factory=factory,
    )
    return adapter, created


def test_updating_source_cookies_invalidates_cache_and_passes_cookie_to_next_client(tmp_path):
    adapter, created = adapter_with_recording_clients(tmp_path)
    adapter.search("first", sources=["QQMusicClient"])

    adapter.update_source_cookies({"QQMusicClient": "synthetic-cookie-not-secret"})
    adapter.search("second", sources=["QQMusicClient"])

    assert len(created) == 2
    assert created[0] is not created[1]
    assert created[0].cookie is None
    assert created[1].cookie == "synthetic-cookie-not-secret"
    assert all(client.searched for client in created)


def test_clearing_source_cookies_invalidates_authenticated_cached_client(tmp_path):
    adapter, created = adapter_with_recording_clients(tmp_path)
    adapter.update_source_cookies({"QQMusicClient": "synthetic-cookie-not-secret"})
    adapter.search("authenticated", sources=["QQMusicClient"])
    adapter.update_source_cookies({})
    adapter.search("cleared", sources=["QQMusicClient"])

    assert len(created) == 2
    assert created[0].cookie == "synthetic-cookie-not-secret"
    assert created[1].cookie is None
