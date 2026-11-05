from engine.adapter import FakeMusicDLAdapter


def test_fake_sources():
    assert [source.id for source in FakeMusicDLAdapter().sources()] == [
        "MiguMusicClient",
        "NeteaseMusicClient",
    ]


def test_fake_search_is_partially_successful_and_cached():
    adapter = FakeMusicDLAdapter()
    page = adapter.search("hello")
    song = page.response.results["MiguMusicClient"][0]
    assert song.downloadable
    assert page.response.failures[0]["source"] == "QQMusicClient"
    assert adapter.get_record(song.song_id).raw["title"] == "Fake Song"


def test_fake_song_id_is_stable():
    adapter = FakeMusicDLAdapter()
    first = adapter.search("hello").response.results["MiguMusicClient"][0].song_id
    second = adapter.search("hello").response.results["MiguMusicClient"][0].song_id
    assert first == second

from engine.adapter import song_from_raw


def test_song_from_raw_converts_fractional_numeric_metadata():
    song = song_from_raw(
        "NeteaseMusicClient",
        {
            "title": "Fractional Metadata",
            "artists": ["Artist"],
            "duration_s": 83.408,
            "file_size_bytes": 1024.0,
            "bitrate": 320.5,
            "download_url": "https://example.invalid/song.mp3",
        },
        "song-id",
    )

    assert song.duration_s == 83
    assert song.file_size_bytes == 1024
    assert song.bitrate == 320
    assert song.quality == "320kbps"
    assert song.downloadable is True


def test_song_from_raw_rejects_non_numeric_metadata_without_failing():
    song = song_from_raw(
        "NeteaseMusicClient",
        {
            "title": "Invalid Metadata",
            "artists": ["Artist"],
            "ext": "mp3",
            "duration_s": "not-a-number",
            "file_size_bytes": object(),
            "bitrate": None,
            "download_url": "https://example.invalid/song.mp3",
        },
        "song-id",
    )

    assert song.duration_s is None
    assert song.file_size_bytes is None
    assert song.bitrate is None
    assert song.quality == "mp3"
    assert song.downloadable is True
