from enum import Enum
from typing import Any, Optional
from pydantic import BaseModel, ConfigDict, Field


class TaskStatus(str, Enum):
    queued = "queued"
    parsing = "parsing"
    downloading = "downloading"
    completed = "completed"
    failed = "failed"
    cancelled = "cancelled"


class SourceInfo(BaseModel):
    id: str
    display_name: str
    enabled: bool = True
    requires_cookie: bool = False
    status: str = "unknown"


class Song(BaseModel):
    song_id: str
    source: str
    title: str
    artists: list[str] = Field(default_factory=list)
    album: Optional[str] = None
    ext: Optional[str] = None
    quality: Optional[str] = None
    file_size_bytes: Optional[int] = None
    duration_s: Optional[int] = None
    bitrate: Optional[int] = None
    cover_url: Optional[str] = None
    downloadable: bool = False


class SourceSearchResult(BaseModel):
    source: str
    songs: list[Song] = Field(default_factory=list)


class SearchRequest(BaseModel):
    keyword: str
    limit_per_source: int = Field(default=5, ge=1, le=20)
    sources: list[str] | None = None


class SearchResponse(BaseModel):
    keyword: str
    results: dict[str, list[Song]] = Field(default_factory=dict)
    failures: list[dict[str, Any]] = Field(default_factory=list)


class DownloadRequest(BaseModel):
    song_id: str


class DownloadTask(BaseModel):
    task_id: str
    song_id: str
    source: str
    title: str
    artists: list[str] = Field(default_factory=list)
    album: Optional[str] = None
    status: TaskStatus = TaskStatus.queued
    progress: int = Field(default=0, ge=0, le=100)
    downloaded_bytes: int = Field(default=0, ge=0)
    total_bytes: Optional[int] = Field(default=None, ge=0)
    speed_bytes_per_second: Optional[int] = Field(default=None, ge=0)
    error_code: Optional[str] = None
    error_message: Optional[str] = None
    created_at: str
    completed_at: Optional[str] = None
    file_path: Optional[str] = None
    file_available: bool = False


class EngineSettings(BaseModel):
    enabled_sources: list[str]
    download_dir: str
    max_concurrent_downloads: int = Field(default=2, ge=1, le=5)
    request_timeout_seconds: int = Field(default=30, ge=5, le=300)


class EngineInfo(BaseModel):
    engine_version: str
    api_version: str
    musicdl_version: str
    status: str = "ok"


class SearchJobSourceState(str, Enum):
    queued = "queued"
    searching = "searching"
    completed = "completed"
    cancelled = "cancelled"
    failed = "failed"


class SearchJobState(str, Enum):
    running = "running"
    cancelled = "cancelled"
    completed = "completed"


class SearchJobSourceStatus(BaseModel):
    model_config = ConfigDict(frozen=True)

    source: str
    display_name: str = ""
    status: SearchJobSourceState
    cancel_requested: bool = False
    result_count: int = Field(default=0, ge=0)
    error_message: Optional[str] = None


class SearchJobStatus(BaseModel):
    model_config = ConfigDict(frozen=True)

    search_job_id: str
    keyword: str
    state: SearchJobState
    cancel_requested: bool = False
    sources: list[SearchJobSourceStatus] = Field(default_factory=list)
    results: dict[str, list[Song]] = Field(default_factory=dict)
    failures: list[dict[str, Any]] = Field(default_factory=list)
    completed_source_count: int = Field(default=0, ge=0)
    total_source_count: int = Field(default=0, ge=0)
    result_count: int = Field(default=0, ge=0)


class SearchJobCreated(BaseModel):
    model_config = ConfigDict(frozen=True)

    search_job_id: str
    state: SearchJobState
