import time
from pathlib import Path

from engine.downloader import ProcessDownloadHandle
from musicdl.modules.utils.data import SongInfo


def test_process_handle_downloads_preloaded_musicdl_song(tmp_path: Path):
    song = SongInfo(
        source="MiguMusicClient",
        song_name="NULL",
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
    assert "worker-task" in str(handle.file_path())
    assert handle.file_path() is not None
    assert handle.file_path().read_bytes() == b"process audio"

def test_worker_process_uses_utf8_environment(tmp_path: Path):
    from engine.downloader import ProcessDownloadHandle
    from engine.adapter import SongRecord
    from engine.models import Song

    song = Song(
        song_id="encoding-test",
        source="MiguMusicClient",
        title="Encoding Test",
        artists=["Artist"],
        ext=".mp3",
        downloadable=True,
    )
    handle = ProcessDownloadHandle(
        record=SongRecord(song=song, raw={}),
        task_id="encoding-task",
        work_dir=tmp_path,
        timeout_seconds=10,
    )
    start_info = handle.build_worker_start_info()

    assert start_info["env"]["PYTHONIOENCODING"] == "utf-8"
    assert start_info["env"]["PYTHONUTF8"] == "1"
    assert start_info["command"][1:3] == ["-m", "engine.worker"]

def test_process_handle_normalizes_dotted_extension_for_musicdl(tmp_path: Path):
    from musicdl.modules.utils.data import SongInfo

    from engine.adapter import SongRecord
    from engine.downloader import ProcessDownloadHandle
    from engine.models import Song

    song_info = SongInfo(
        source="NeteaseMusicClient",
        song_name="Dotted Extension Song",
        singers="Worker Artist",
        album="Worker Album",
        ext="flac",
        identifier="dotted-extension-test",
        download_url="https://example.invalid/unused.flac",
        download_url_status={"ok": True},
        downloaded_contents=b"flac audio",
        protocol="HTTP",
        work_dir=str(tmp_path),
    )
    song = Song(
        song_id="dotted-extension-test",
        source=song_info.source,
        title=song_info.song_name,
        artists=["Worker Artist"],
        album=song_info.album,
        ext=".flac",
        quality="flac",
        file_size_bytes=10,
        downloadable=True,
    )
    raw = song_info.todict()
    raw["ext"] = ".flac"
    record = SongRecord(song=song, raw=raw)

    handle = ProcessDownloadHandle(
        record=record,
        task_id="dotted-extension-task",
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
    assert handle.file_path().suffix.lower() == ".flac"
    assert handle.file_path().read_bytes() == b"flac audio"
