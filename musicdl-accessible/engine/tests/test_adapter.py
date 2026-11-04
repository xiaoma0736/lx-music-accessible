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
