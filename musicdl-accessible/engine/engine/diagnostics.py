import os
import platform
import sys
import time
import uuid
from pathlib import Path
from typing import Callable, Iterable

from pydantic import BaseModel, Field

from .logging_setup import DEFAULT_LOG_FILE
from .models import SourceInfo
from . import upstream as upstream_module


ENGINE_ROOT = Path(__file__).resolve().parents[1]


class DiagnosticsInfo(BaseModel):
    engine_version: str
    api_version: str
    musicdl_version: str
    python_version: str
    python_executable: str
    platform: str
    engine_pid: int
    engine_uptime_seconds: int = Field(ge=0)
    engine_root: str
    download_directory: str
    download_directory_writable: bool
    search_work_directory: str
    search_work_directory_writable: bool
    upstream_project: str
    upstream_locked_version: str
    source_count: int = Field(ge=0)
    cookie_source_count: int = Field(ge=0)
    proxy_configured: bool
    log_directory: str
    log_file_path: str


def probe_directory_writability(directory: Path) -> bool:
    """Create and delete one uniquely named file without exposing failures."""
    target = Path(directory)
    probe_path = target / f"musicdl-diagnostic-{uuid.uuid4().hex}.tmp"
    try:
        if not target.is_dir():
            return False
        with probe_path.open("xb") as probe_file:
            probe_file.write(b"musicdl diagnostics writability probe")
        probe_path.unlink()
        return not probe_path.exists()
    except (OSError, ValueError):
        return False


def build_diagnostics(
    *,
    musicdl_version: str,
    download_dir: Path,
    search_work_dir: Path,
    sources: Iterable[SourceInfo],
    started_at: float | None = None,
    now: float | None = None,
    monotonic: Callable[[], float] = time.monotonic,
    log_directory: Path | None = None,
    log_file_path: Path | None = None,
    proxy_configured: bool = False,
) -> DiagnosticsInfo:
    current = monotonic() if now is None else now
    started = monotonic() if started_at is None else started_at
    lock = upstream_module.read_lock(upstream_module.LOCK_PATH)
    source_metadata = list(sources)
    selected_log_directory = DEFAULT_LOG_FILE.parent if log_directory is None else Path(log_directory)
    selected_log_file = DEFAULT_LOG_FILE if log_file_path is None else Path(log_file_path)

    return DiagnosticsInfo(
        engine_version="0.1.0",
        api_version="v1",
        musicdl_version=str(musicdl_version),
        python_version=platform.python_version(),
        python_executable=sys.executable or "",
        platform=platform.platform(),
        engine_pid=os.getpid(),
        engine_uptime_seconds=max(0, int(current - started)),
        engine_root=str(ENGINE_ROOT),
        download_directory=str(Path(download_dir)),
        download_directory_writable=probe_directory_writability(Path(download_dir)),
        search_work_directory=str(Path(search_work_dir)),
        search_work_directory_writable=probe_directory_writability(Path(search_work_dir)),
        upstream_project=str(lock.get("project", "")),
        upstream_locked_version=str(lock.get("stable_version", "")),
        source_count=len(source_metadata),
        cookie_source_count=sum(1 for source in source_metadata if source.requires_cookie),
        proxy_configured=bool(proxy_configured),
        log_directory=str(selected_log_directory),
        log_file_path=str(selected_log_file),
    )
