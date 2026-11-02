from engine.models import DownloadTask, EngineInfo, SearchResponse, Song, TaskStatus


def test_song_model_uses_snake_case():
    song = Song(
        song_id="abc",
        source="NeteaseMusicClient",
        title="Title",
        artists=["Artist"],
        album="Album",
        ext="mp3",
        quality="standard",
        file_size_bytes=123,
        duration_s=180,
        downloadable=True,
    )
    assert song.model_dump()["file_size_bytes"] == 123


def test_failed_source_is_isolated():
    response = SearchResponse(
        keyword="hello",
        results={},
        failures=[{
            "source": "QQMusicClient",
            "code": "source_search_failed",
            "message": "blocked",
        }],
    )
    assert response.failures[0]["source"] == "QQMusicClient"


def test_new_task_defaults():
    task = DownloadTask(
        task_id="t1",
        song_id="abc",
        source="MiguMusicClient",
        title="Title",
        artists=["Artist"],
        album="Album",
        created_at="2026-10-28T00:00:00Z",
    )
    assert task.status is TaskStatus.queued
    assert task.progress == 0
    assert not task.file_available


def test_engine_info_locks_upstream():
    info = EngineInfo(
        engine_version="0.1.0",
        api_version="v1",
        musicdl_version="2.14.0",
    )
    assert info.musicdl_version == "2.14.0"
