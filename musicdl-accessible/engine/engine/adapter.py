from dataclasses import dataclass
from hashlib import sha256
from pathlib import Path
from typing import Any, Protocol, runtime_checkable

from .models import SearchResponse, Song, SourceInfo


@dataclass
class SongRecord:
    song: Song
    raw: dict[str, Any]


@dataclass
class SearchPage:
    response: SearchResponse
    records: dict[str, SongRecord]


@runtime_checkable
class DownloadHandle(Protocol):
    def poll(self) -> None: ...
    def is_finished(self) -> bool: ...
    def succeeded(self) -> bool: ...
    def file_path(self) -> Path | None: ...
    def downloaded_bytes(self) -> int: ...
    def total_bytes(self) -> int | None: ...
    def failure(self) -> str | None: ...
    def cancel(self) -> None: ...


@runtime_checkable
class MusicDLAdapterLike(Protocol):
    def sources(self) -> list[SourceInfo]: ...
    def update_source_cookies(self, cookies: dict[str, str]) -> None: ...
    def update_proxy(self, proxy: object | None) -> None: ...
    def search(
        self,
        keyword: str,
        limit_per_source: int = 5,
        sources: list[str] | None = None,
    ) -> SearchPage: ...
    def get_record(self, song_id: str) -> SongRecord: ...
    def start_download(self, record: SongRecord, task_id: str, download_dir: Path) -> DownloadHandle: ...


def stable_song_id(source: str, raw: dict[str, Any]) -> str:
    artists = raw.get("artists", [])
    if isinstance(artists, str):
        artist_material = artists
    else:
        artist_material = "|".join(str(artist) for artist in artists)
    material = "|".join([
        source,
        str(raw.get("title", "")),
        artist_material,
        str(raw.get("album", "")),
        str(raw.get("download_url", "")),
    ])
    return sha256(material.encode("utf-8")).hexdigest()[:32]


def optional_int(value: Any) -> int | None:
    if value is None or isinstance(value, bool):
        return None
    try:
        return round(float(value))
    except (TypeError, ValueError, OverflowError):
        return None

def song_from_raw(source: str, raw: dict[str, Any], song_id: str) -> Song:
    artists = raw.get("artists", [])
    if isinstance(artists, str):
        artists = [artist.strip() for artist in artists.split(",") if artist.strip()]
    ext = raw.get("ext")
    if ext and not ext.startswith("."):
        ext = f".{ext}"
    bitrate = optional_int(raw.get("bitrate"))
    quality = f"{bitrate}kbps" if bitrate else (ext.removeprefix(".") if ext else None)
    return Song(
        song_id=song_id,
        source=source,
        title=str(raw.get("title") or raw.get("song_name") or "Unknown"),
        artists=artists,
        album=raw.get("album"),
        ext=ext,
        quality=quality,
        file_size_bytes=optional_int(raw.get("file_size_bytes")),
        duration_s=optional_int(raw.get("duration_s")),
        bitrate=bitrate,
        cover_url=raw.get("cover_url"),
        downloadable=bool(raw.get("download_url")),
    )


class FakeMusicDLAdapter:
    """Deterministic adapter for offline API and task tests."""

    def __init__(self) -> None:
        self.records: dict[str, SongRecord] = {}
        self.source_cookies: dict[str, str] = {}
        self.proxy: object | None = None

    def sources(self) -> list[SourceInfo]:
        return [
            SourceInfo(id="MiguMusicClient", display_name="Migu Music"),
            SourceInfo(id="NeteaseMusicClient", display_name="NetEase Music"),
        ]

    def update_source_cookies(self, cookies: dict[str, str]) -> None:
        self.source_cookies = dict(cookies)

    def update_proxy(self, proxy: object | None) -> None:
        self.proxy = proxy

    def search(
        self,
        keyword: str,
        limit_per_source: int = 5,
        sources: list[str] | None = None,
    ) -> SearchPage:
        del limit_per_source
        del sources
        response = SearchResponse(keyword=keyword, results={}, failures=[])
        raw = {
            "title": "Fake Song",
            "artists": ["Fake Artist"],
            "album": "Fake Album",
            "ext": "mp3",
            "download_url": "https://example.invalid/fake.mp3",
            "file_size_bytes": 1024,
            "duration_s": 180,
        }
        song_id = stable_song_id("MiguMusicClient", raw)
        song = song_from_raw("MiguMusicClient", raw, song_id)
        song.downloadable = True
        response.results["MiguMusicClient"] = [song]
        self.records[song_id] = SongRecord(song=song, raw=raw)
        response.failures.append({
            "source": "QQMusicClient",
            "code": "source_search_failed",
            "message": "Simulated single-source failure",
        })
        return SearchPage(response=response, records=self.records)

    def get_record(self, song_id: str) -> SongRecord:
        return self.records[song_id]

    def start_download(self, record: SongRecord, task_id: str, download_dir: Path) -> DownloadHandle:
        from .downloader import FakeDownloadHandle

        return FakeDownloadHandle(record=record, task_id=task_id, output_dir=download_dir)
