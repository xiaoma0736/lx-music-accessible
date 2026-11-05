import time
from pathlib import Path

from engine.downloader import ProcessDownloadHandle
from musicdl.modules.utils.data import SongInfo


def test_process_handle_downloads_preloaded_musicdl_song(tmp_path: Path):
    song = SongInfo(
        source="MiguMusicClient",
        song_name="Worker Song",
        singers="Worker Artist",
        album="Worker Album",
        ext="mp3",
        identifier="worker-test",
        download_url="https://example.invalid/unused.mp3",
        download_url_status={"ok": True},
        downloaded_contents=b"process audio",
        protocol="HTTP",
        work_dir=str(tmp_path),
    )
    from engine.adapter import SongRecord
    from engine.models import Song

    converted = Song(
        song_id="worker-test", source=song.source, title=song.song_name,
        artists=["Worker Artist"], album=song.album, ext=".mp3",
        quality="mp3", file_size_bytes=13, downloadable=True,
    )
    record = SongRecord(song=converted, raw=song.todict())
    handle = ProcessDownloadHandle(
        record=record,
        task_id="worker-task",
        work_dir=tmp_path / "downloads",
        timeout_seconds=10,
    )
    for _ in range(200):
        handle.poll()
        if handle.is_finished():
            break
        time.sleep(0.05)
    assert handle.succeeded(), handle.failure()
    assert handle.file_path() is not None
    assert handle.file_path().read_bytes() == b"process audio"
