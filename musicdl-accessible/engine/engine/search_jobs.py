from concurrent.futures import ThreadPoolExecutor
import logging
import threading
from dataclasses import dataclass, field
from typing import Any
from uuid import uuid4

from .error_catalog import ErrorCategory, normalize_failure
from .logging_setup import ENGINE_LOGGER_NAME, log_event
from .adapter import MusicDLAdapterLike, SearchPage
from .models import (
    SearchJobCreated,
    SearchJobSourceState,
    SearchJobSourceStatus,
    SearchJobState,
    SearchJobStatus,
    Song,
)


@dataclass
class _SourceState:
    source: str
    display_name: str = ""
    status: SearchJobSourceState = SearchJobSourceState.queued
    cancel_requested: bool = False
    result_count: int = 0
    error_message: str | None = None


@dataclass
class _JobState:
    search_job_id: str
    keyword: str
    state: SearchJobState = SearchJobState.running
    cancel_requested: bool = False
    sources: dict[str, _SourceState] = field(default_factory=dict)
    results: dict[str, list[Song]] = field(default_factory=dict)
    failures: list[dict[str, Any]] = field(default_factory=list)
    completed_source_count: int = 0


class SearchJobManager:
    """Create and poll in-memory, per-source search jobs."""

    def __init__(
        self,
        adapter: MusicDLAdapterLike,
        event_logger: logging.Logger | None = None,
    ) -> None:
        self._adapter = adapter
        self._event_logger = event_logger or logging.getLogger(ENGINE_LOGGER_NAME)
        self._lock = threading.Lock()
        self._jobs: dict[str, _JobState] = {}

    def start(
        self,
        keyword: str,
        limit_per_source: int,
        sources: list[str] | None = None,
        unknown_sources: list[str] | None = None,
    ) -> SearchJobCreated:
        source_infos = self._adapter.sources()
        enabled_source_ids = {
            source.id
            for source in source_infos
            if source.enabled
        }
        source_display_names = {
            source.id: getattr(source, "display_name", source.id)
            for source in source_infos
        }
        valid_sources: list[str] = []
        unknown: list[str] = []

        if sources is None:
            valid_sources = [
                source.id
                for source in source_infos
                if source.enabled
            ]
        else:
            for source in sources:
                if source in valid_sources or source in unknown:
                    continue
                if source in enabled_source_ids:
                    valid_sources.append(source)
                else:
                    unknown.append(source)

        if unknown_sources is not None:
            for source in unknown_sources:
                if source not in unknown and source not in valid_sources:
                    unknown.append(source)

        search_job_id = uuid4().hex
        job = _JobState(search_job_id=search_job_id, keyword=keyword)
        for source in valid_sources:
            job.sources[source] = _SourceState(
                source=source,
                display_name=source_display_names.get(source, source),
            )
        for source in unknown:
            job.sources[source] = _SourceState(
                source=source,
                display_name=source_display_names.get(source, source),
                status=SearchJobSourceState.failed,
                error_message="Requested source is not enabled.",
            )
            job.failures.append({
                "source": source,
                "code": "unknown_source_requested",
                "message": "Requested source is not enabled.",
            })
            job.completed_source_count += 1

        with self._lock:
            self._jobs[search_job_id] = job
            if job.completed_source_count == len(job.sources):
                job.state = SearchJobState.completed
            state = job.state

        log_event(
            self._event_logger,
            "search.job_created",
            component="search",
            search_job_id=search_job_id,
            source_count=len(job.sources),
            state=state.value,
        )
        if job.state is not SearchJobState.running:
            self._log_job_finished(job)

        if valid_sources:
            executor = ThreadPoolExecutor(
                max_workers=len(valid_sources),
                thread_name_prefix="search-job",
            )
            futures = [
                executor.submit(
                    self._search_source,
                    search_job_id,
                    keyword,
                    limit_per_source,
                    source,
                )
                for source in valid_sources
            ]
            shutdown_remaining = len(futures)
            shutdown_lock = threading.Lock()

            def finish_executor(_future) -> None:
                nonlocal shutdown_remaining
                with shutdown_lock:
                    shutdown_remaining -= 1
                    if shutdown_remaining == 0:
                        executor.shutdown(wait=False, cancel_futures=True)

            for future in futures:
                future.add_done_callback(finish_executor)

        return SearchJobCreated(
            search_job_id=search_job_id,
            state=state,
        )

    def get(self, search_job_id: str) -> SearchJobStatus:
        with self._lock:
            job = self._jobs[search_job_id]
            return self._snapshot(job)

    def cancel(self, search_job_id: str) -> SearchJobStatus:
        with self._lock:
            job = self._jobs[search_job_id]
            requested_state = job.state.value
            log_event(
                self._event_logger,
                "search.job_cancel_requested",
                component="search",
                search_job_id=search_job_id,
                state=requested_state,
            )
            job.cancel_requested = True
            for source_state in job.sources.values():
                source_state.cancel_requested = True
                if source_state.status == SearchJobSourceState.queued:
                    self._mark_source_cancelled(job, source_state)

            if job.completed_source_count == len(job.sources):
                job.state = SearchJobState.cancelled
            snapshot = self._snapshot(job)
        return snapshot

    @staticmethod
    def _snapshot(job: _JobState) -> SearchJobStatus:
        return SearchJobStatus(
            search_job_id=job.search_job_id,
            keyword=job.keyword,
            state=job.state,
            cancel_requested=job.cancel_requested,
            sources=[
                SearchJobSourceStatus(
                    source=source_state.source,
                    display_name=source_state.display_name,
                    status=source_state.status,
                    cancel_requested=source_state.cancel_requested,
                    result_count=source_state.result_count,
                    error_message=source_state.error_message,
                )
                for source_state in job.sources.values()
            ],
            results={
                source: [song.model_copy(deep=True) for song in songs]
                for source, songs in job.results.items()
            },
            failures=[dict(failure) for failure in job.failures],
            completed_source_count=job.completed_source_count,
            total_source_count=len(job.sources),
            result_count=sum(len(songs) for songs in job.results.values()),
        )

    def _search_source(
        self,
        search_job_id: str,
        keyword: str,
        limit_per_source: int,
        source: str,
    ) -> None:
        with self._lock:
            job = self._jobs.get(search_job_id)
            if job is None:
                return
            source_state = job.sources.get(source)
            if source_state is None:
                return
            if job.cancel_requested or source_state.status != SearchJobSourceState.queued:
                return
            source_state.status = SearchJobSourceState.searching

        try:
            try:
                page = self._adapter.search(keyword, limit_per_source, [source])
            except Exception as error:
                self._fail_source(
                    search_job_id,
                    source,
                    f"{type(error).__name__}: {error}",
                )
                return

            response_failure = self._response_failure_for_source(page, source)
            if response_failure is not None:
                self._fail_source(search_job_id, source, response_failure)
                return

            songs = page.response.results.get(source)
            if songs is None:
                self._fail_source(
                    search_job_id,
                    source,
                    f"Source {source!r} did not return results.",
                )
                return
            copied_songs = [song.model_copy(deep=True) for song in songs]

            with self._lock:
                job = self._jobs.get(search_job_id)
                if job is None:
                    return
                source_state = job.sources.get(source)
                if source_state is None:
                    return
                if job.cancel_requested:
                    if source_state.status == SearchJobSourceState.searching:
                        self._mark_source_cancelled(job, source_state)
                    return
                if source_state.status != SearchJobSourceState.searching:
                    return
                source_state.status = SearchJobSourceState.completed
                source_state.result_count = len(copied_songs)
                job.results[source] = copied_songs
                self._finish_source(job)
        except Exception as error:
            self._fail_source(
                search_job_id,
                source,
                f"{type(error).__name__}: {error}",
            )

    @staticmethod
    def _response_failure_for_source(
        page: SearchPage,
        source: str,
    ) -> dict[str, Any] | None:
        for failure in page.response.failures:
            if failure.get("source") == source:
                return dict(failure)
        return None

    def _fail_source(
        self,
        search_job_id: str,
        source: str,
        failure: dict[str, Any] | str,
    ) -> None:
        if isinstance(failure, str):
            code, message = normalize_failure(failure)
        else:
            failure_record = dict(failure)
            original_code = str(failure_record.get("code") or "")
            if original_code == "unknown_source_requested":
                code = original_code
                message = str(failure_record.get("message"))
            else:
                try:
                    category = ErrorCategory(original_code)
                except ValueError:
                    code, message = normalize_failure(
                        str(failure_record.get("message") or "")
                    )
                else:
                    code = category.value
                    message = normalize_failure(code)[1]

        with self._lock:
            job = self._jobs.get(search_job_id)
            if job is None:
                return
            source_state = job.sources.get(source)
            if source_state is None:
                return
            if job.cancel_requested:
                if source_state.status == SearchJobSourceState.searching:
                    self._mark_source_cancelled(job, source_state)
                return
            if source_state.status != SearchJobSourceState.searching:
                return
            if code == ErrorCategory.source_no_results.value:
                source_state.status = SearchJobSourceState.completed
                source_state.result_count = 0
                job.results[source] = []
                self._finish_source(job)
                return

            source_state.status = SearchJobSourceState.failed
            source_state.result_count = 0
            source_state.error_message = message
            job.failures.append({
                "source": source,
                "code": code,
                "message": message,
            })
            self._finish_source(job)

    def _mark_source_cancelled(
        self,
        job: _JobState,
        source_state: _SourceState,
    ) -> None:
        source_state.status = SearchJobSourceState.cancelled
        source_state.cancel_requested = True
        source_state.result_count = 0
        source_state.error_message = None
        self._finish_source(job)

    def _finish_source(self, job: _JobState) -> None:
        job.completed_source_count += 1
        if job.completed_source_count == len(job.sources):
            job.state = (
                SearchJobState.cancelled
                if job.cancel_requested
                else SearchJobState.completed
            )
            self._log_job_finished(job)

    def _log_job_finished(self, job: _JobState) -> None:
        log_event(
            self._event_logger,
            "search.job_finished",
            component="search",
            search_job_id=job.search_job_id,
            state=job.state.value,
            completed_source_count=job.completed_source_count,
            total_source_count=len(job.sources),
            result_count=sum(len(songs) for songs in job.results.values()),
        )
