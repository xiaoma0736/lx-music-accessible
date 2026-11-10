import threading
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Callable

from .adapter import SearchPage, SongRecord, stable_song_id, song_from_raw
from .error_catalog import ErrorCategory, normalize_failure
from .models import SearchResponse, SourceInfo


DEFAULT_SOURCE_IDS = [
    "MiguMusicClient",
    "NeteaseMusicClient",
    "QQMusicClient",
    "KuwoMusicClient",
    "QianqianMusicClient",
]

SOURCE_DISPLAY_NAMES = {
    "MiguMusicClient": "咪咕音乐",
    "NeteaseMusicClient": "网易云音乐",
    "QQMusicClient": "QQ音乐",
    "KuwoMusicClient": "酷我音乐",
    "QianqianMusicClient": "千千音乐",
}

SOURCE_COOKIE_REQUIREMENTS = {
    "QQMusicClient": True,
}


@dataclass
class SourceSearchOutcome:
    source: str
    records: list[SongRecord]
    error: Exception | None = None


def song_record_from_songinfo(song: Any) -> SongRecord:
    raw = song.todict()
    title = str(song.song_name or raw.get("song_name") or "Unknown")
    singers = song.singers or raw.get("singers") or ""
    if isinstance(singers, str):
        artists = [artist.strip() for artist in singers.split(";") if artist.strip()]
    else:
        artists = [str(artist) for artist in singers]
    ext = song.ext or raw.get("ext")
    if ext and not str(ext).startswith("."):
        ext = f".{ext}"
    normalized = {
        **raw,
        "title": title,
        "artists": artists,
        "album": song.album or raw.get("album"),
        "ext": ext,
        "file_size_bytes": song.file_size_bytes or raw.get("file_size_bytes"),
        "duration_s": song.duration_s or raw.get("duration_s"),
        "bitrate": song.bitrate or raw.get("bitrate"),
        "cover_url": song.cover_url or raw.get("cover_url"),
        "download_url": song.download_url,
    }
    identity_material = str(song.identifier or raw.get("identifier") or "")
    if identity_material:
        from hashlib import sha256

        song_id = sha256(
            f"{song.source}|{identity_material}".encode("utf-8")
        ).hexdigest()[:32]
    else:
        song_id = stable_song_id(str(song.source), normalized)
    converted = song_from_raw(str(song.source), normalized, song_id)
    converted.downloadable = bool(song.with_valid_download_url)
    return SongRecord(song=converted, raw=normalized)


def build_musicdl_client(
    source: str,
    work_dir: Path,
    search_size: int,
    cookie: str | None = None,
) -> Any:
    from musicdl.musicdl import MusicClient

    return MusicClient(
        music_sources=[source],
        init_music_clients_cfg={
            source: {
                "work_dir": str(work_dir / "search"),
                "search_size_per_source": search_size,
                "search_size_per_page": search_size,
                "strict_limit_search_size_per_page": True,
                "disable_print": True,
                "max_retries": 2,
                "maintain_session": False,
                "default_search_cookies": cookie or "",
            }
        },
    )


class MusicDLAdapter:
    def __init__(
        self,
        enabled_sources: list[str] | None = None,
        work_dir: Path | None = None,
        search_size: int = 5,
        client_factory: Callable[..., Any] | None = None,
    ):
        self.enabled_sources = enabled_sources or DEFAULT_SOURCE_IDS
        self.work_dir = Path(work_dir or Path("downloads"))
        self.search_size = search_size
        self.client_factory = client_factory or build_musicdl_client
        self.records: dict[str, SongRecord] = {}
        self._clients: dict[str, tuple[int, Any]] = {}
        self._clients_lock = threading.Lock()
        self._source_cookies: dict[str, str] = {}

    def update_source_cookies(self, cookies: dict[str, str]) -> None:
        normalized = {
            source: str(cookie)
            for source, cookie in cookies.items()
            if SOURCE_COOKIE_REQUIREMENTS.get(source, False)
        }
        with self._clients_lock:
            affected_sources = set(self._source_cookies) | set(normalized)
            for source in affected_sources:
                self._clients.pop(source, None)
            self._source_cookies = normalized

    def sources(self) -> list[SourceInfo]:
        return [
            SourceInfo(
                id=source,
                display_name=SOURCE_DISPLAY_NAMES.get(source, source),
                enabled=source in self.enabled_sources,
                requires_cookie=SOURCE_COOKIE_REQUIREMENTS.get(source, False),
            )
            for source in DEFAULT_SOURCE_IDS
        ]

    def _client_for(self, source: str, limit_per_source: int) -> Any:
        with self._clients_lock:
            cached = self._clients.get(source)
            if cached is not None and cached[0] == limit_per_source:
                return cached[1]

            cookie = self._source_cookies.get(source)
            if cookie is None:
                client = self.client_factory(source, self.work_dir, limit_per_source)
            else:
                client = self.client_factory(
                    source,
                    self.work_dir,
                    limit_per_source,
                    cookie=cookie,
                )
            self._clients[source] = (limit_per_source, client)
            return client

    def search(
        self,
        keyword: str,
        limit_per_source: int = 5,
        sources: list[str] | None = None,
    ) -> SearchPage:
        if limit_per_source < 1:
            limit_per_source = 1

        if sources is None:
            requested_sources = self.enabled_sources
        else:
            enabled_source_ids = set(self.enabled_sources)
            seen: set[str] = set()
            requested_sources = []
            for source in sources:
                if source in enabled_source_ids and source not in seen:
                    requested_sources.append(source)
                    seen.add(source)

        response = SearchResponse(keyword=keyword, results={}, failures=[])
        for source in requested_sources:
            response.results[source] = []

        records: dict[str, SongRecord] = {}

        def search_source(source: str) -> list[SongRecord]:
            client = self._client_for(source, limit_per_source)
            raw_results = client.search(keyword=keyword)
            songs = list(raw_results.get(source, []))
            return [song_record_from_songinfo(song) for song in songs]

        if requested_sources:
            with ThreadPoolExecutor(max_workers=len(requested_sources)) as executor:
                futures = {
                    source: executor.submit(search_source, source)
                    for source in requested_sources
                }
                for source, future in futures.items():
                    try:
                        converted = future.result()
                        response.results[source] = [record.song for record in converted]
                        records.update({record.song.song_id: record for record in converted})
                    except Exception as error:
                        code, message = normalize_failure(
                            f"{type(error).__name__}: {error}"
                        )
                        if code != ErrorCategory.source_no_results.value:
                            response.failures.append({
                                "source": source,
                                "code": code,
                                "message": message,
                            })
        self.records.update(records)
        return SearchPage(response=response, records=self.records)

    def get_record(self, song_id: str) -> SongRecord:
        return self.records[song_id]

    def start_download(
        self,
        record: SongRecord,
        task_id: str,
        download_dir: Path,
    ):
        from .downloader import ProcessDownloadHandle

        return ProcessDownloadHandle(
            record=record,
            task_id=task_id,
            work_dir=download_dir,
        )
