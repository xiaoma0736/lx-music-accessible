import logging
import shutil
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from .adapter import MusicDLAdapterLike, SongRecord
from .event_bus import EventBus, time_iso_now
from .logging_setup import ENGINE_LOGGER_NAME, log_event
from .redaction import redact_exception
from .error_catalog import ErrorCategory, normalize_failure
from .errors import EngineError, EngineErrorCode
from .models import DownloadRequest, DownloadTask, TaskStatus


def classify_download_failure(reason: str) -> tuple[str, str]:
    """Return a stable code and safe action text for a download failure."""
    return normalize_failure(reason)

DOWNLOAD_RESERVE_BYTES = 64 * 1024 * 1024


class TaskManager:
    def __init__(
        self,
        adapter: MusicDLAdapterLike,
        download_dir: Path,
        max_concurrent_downloads: int = 2,
        event_logger: logging.Logger | None = None,
    ):
        self.adapter = adapter
        self.download_dir = Path(download_dir)
        self.download_dir.mkdir(parents=True, exist_ok=True)
        self.max_concurrent_downloads = max_concurrent_downloads
        self.tasks: dict[str, DownloadTask] = {}
        self.handles: dict[str, object] = {}
        self.records: dict[str, SongRecord] = {}
        self.bus = EventBus()
        self._event_logger = event_logger or logging.getLogger(ENGINE_LOGGER_NAME)
        self.executor = ThreadPoolExecutor(max_workers=max_concurrent_downloads)
        self._last_sample: dict[str, tuple[int, float]] = {}
        self.pending_cancels: set[str] = set()

    def create(self, request: DownloadRequest) -> DownloadTask:
        try:
            record = self.adapter.get_record(request.song_id)
        except KeyError as error:
            raise EngineError(
                EngineErrorCode.not_found,
                "Song search record expired; search again.",
            ) from error
        if not record.song.downloadable:
            raise EngineError(
                EngineErrorCode.invalid_request,
                "This search result is not downloadable.",
            )
        task_id = str(uuid.uuid4())
        task = DownloadTask(
            task_id=task_id,
            song_id=record.song.song_id,
            source=record.song.source,
            title=record.song.title,
            artists=record.song.artists,
            album=record.song.album,
            total_bytes=record.song.file_size_bytes,
            created_at=time_iso_now(),
        )
        self.tasks[task_id] = task
        self.records[task_id] = record
        log_event(
            self._event_logger,
            "download.task_created",
            component="download",
            task_id=task_id,
            state=task.status.value,
        )
        self.bus.publish(
            "download.started",
            task_id,
            {"title": task.title, "source": task.source},
        )
        self.executor.submit(self._start, task_id)
        return task.model_copy()

    def _start(self, task_id: str) -> None:
        task = self.tasks[task_id]
        if task_id in self.pending_cancels:
            self._cancel(task)
            return
        try:
            required_bytes = DOWNLOAD_RESERVE_BYTES + (task.total_bytes or 0)
            free_bytes = shutil.disk_usage(self.download_dir).free
            if free_bytes < required_bytes:
                code, message = classify_download_failure(
                    ErrorCategory.disk_space_low.value
                )
                self._fail(task, code, message)
                return
            handle = self.adapter.start_download(self.records[task_id], task_id, self.download_dir)
            self.handles[task_id] = handle
            if task_id in self.pending_cancels:
                handle.cancel()
                self._cancel(task)
                return
            task.status = TaskStatus.downloading
            self.bus.publish(
                "download.progress",
                task_id,
                {"progress": task.progress},
            )
        except Exception as error:
            self._fail(
                task,
                *classify_download_failure(
                    f"{type(error).__name__}: {error}"
                ),
            )

    def poll_once(self) -> None:
        for task_id, handle in list(self.handles.items()):
            task = self.tasks[task_id]
            if task.status in {
                TaskStatus.completed,
                TaskStatus.failed,
                TaskStatus.cancelled,
            }:
                self.handles.pop(task_id, None)
                continue
            try:
                handle.poll()
            except Exception as error:
                error_code, error_message = classify_download_failure(redact_exception(error))
                log_event(
                    self._event_logger,
                    "download.poll_failed",
                    component="download",
                    message=f"download poll failed: {redact_exception(error)}",
                    task_id=task_id,
                    error_code=error_code,
                )
                self._fail(task, error_code, error_message)
                continue
            downloaded = handle.downloaded_bytes()
            now = time.monotonic()
            previous = self._last_sample.get(task_id)
            if previous is None:
                self._last_sample[task_id] = (downloaded, now)
            else:
                previous_bytes, previous_time = previous
                elapsed = max(now - previous_time, 0.000001)
                task.speed_bytes_per_second = max(
                    0,
                    int((downloaded - previous_bytes) / elapsed),
                )
                self._last_sample[task_id] = (downloaded, now)
            task.downloaded_bytes = downloaded
            total = handle.total_bytes() or task.total_bytes
            task.total_bytes = total
            if total:
                task.progress = min(99, int(task.downloaded_bytes * 100 / total))
            if not handle.is_finished():
                continue
            if handle.succeeded():
                reported_path = handle.file_path()
                path = self._safe_completed_path(reported_path)
                task.file_path = str(path) if path else None
                task.file_available = path is not None
                if task.file_available:
                    task.status = TaskStatus.completed
                    task.progress = 100
                    task.speed_bytes_per_second = 0
                else:
                    task.status = TaskStatus.failed
                    task.error_code, task.error_message = classify_download_failure(
                        ErrorCategory.file_not_available.value
                    )
                task.completed_at = time_iso_now()
                self._log_task_finished(task)
                self.bus.publish(
                    "download.completed",
                    task_id,
                    {"file_available": task.file_available},
                )
            else:
                reason = handle.failure() or "unknown download failure"
                if reason == "cancelled":
                    self._cancel(task)
                else:
                    error_code, error_message = classify_download_failure(reason)
                    self._fail(task, error_code, error_message)
            self.handles.pop(task_id, None)
            self._last_sample.pop(task_id, None)

    def list_tasks(self) -> list[DownloadTask]:
        return [task.model_copy() for task in self.tasks.values()]

    def get(self, task_id: str) -> DownloadTask:
        return self._require(task_id).model_copy()

    def cancel(self, task_id: str) -> DownloadTask:
        task = self._require(task_id)
        if task.status in {
            TaskStatus.completed,
            TaskStatus.failed,
            TaskStatus.cancelled,
        }:
            raise EngineError(
                EngineErrorCode.task_not_cancellable,
                f"Task is already {task.status.value}.",
            )
        handle = self.handles.get(task_id)
        if handle:
            handle.cancel()
        else:
            self.pending_cancels.add(task_id)
        return task.model_copy()

    def retry(self, task_id: str) -> DownloadTask:
        original = self._require(task_id)
        return self.create(DownloadRequest(song_id=original.song_id))

    def file_path(self, task_id: str) -> Path:
        task = self._require(task_id)
        if (
            task.status is not TaskStatus.completed
            or not task.file_available
            or not task.file_path
        ):
            raise EngineError(
                EngineErrorCode.file_not_available,
                "Completed file is not available.",
            )
        path = self._safe_completed_path(Path(task.file_path))
        if path is None:
            raise EngineError(
                EngineErrorCode.file_not_available,
                "File is outside the engine download directory.",
            )
        return path

    def events(self, after_id: int = 0) -> list[dict]:
        return self.bus.events(after_id=after_id)

    def _safe_completed_path(self, path: Path | None) -> Path | None:
        if path is None:
            return None
        try:
            resolved_path = path.resolve(strict=True)
            download_root = self.download_dir.resolve()
        except OSError:
            return None
        if download_root not in resolved_path.parents:
            return None
        return resolved_path

    def _cancel(self, task: DownloadTask) -> None:
        self.pending_cancels.discard(task.task_id)
        task.status = TaskStatus.cancelled
        task.completed_at = time_iso_now()
        self._log_task_finished(task)
        self.bus.publish("download.cancelled", task.task_id)

    def _log_task_finished(self, task: DownloadTask) -> None:
        log_event(
            self._event_logger,
            "download.task_finished",
            component="download",
            task_id=task.task_id,
            state=task.status.value,
            downloaded_bytes=task.downloaded_bytes,
            total_bytes=task.total_bytes,
            error_code=task.error_code or "",
        )

    def _require(self, task_id: str) -> DownloadTask:
        try:
            return self.tasks[task_id]
        except KeyError as error:
            raise EngineError(
                EngineErrorCode.not_found,
                "Download task not found.",
            ) from error

    def _fail(self, task: DownloadTask, code: str, message: str) -> None:
        task.status = TaskStatus.failed
        task.error_code = code
        task.error_message = message
        task.completed_at = time_iso_now()
        self._log_task_finished(task)
        self.bus.publish(
            "download.failed",
            task.task_id,
            {"error_code": code, "message": message},
        )
