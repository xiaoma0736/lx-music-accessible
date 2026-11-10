from importlib.metadata import PackageNotFoundError, version
import logging
from pathlib import Path
import os
import time
from typing import Annotated, Optional

from fastapi import Depends, FastAPI, Header, Request
from fastapi.responses import FileResponse, JSONResponse, Response
from pydantic import BaseModel

from .diagnostics import DiagnosticsInfo, build_diagnostics
from .error_catalog import ErrorCategory, normalize_failure
from .logging_setup import DEFAULT_LOG_FILE, configure_logging, log_event
from .adapter import FakeMusicDLAdapter, MusicDLAdapterLike
from .musicdl_adapter import parse_proxy_configuration
from .errors import EngineError, EngineErrorCode
from .models import (
    DownloadRequest,
    DownloadTask,
    EngineInfo,
    EngineSettings,
    SearchJobCreated,
    SearchJobStatus,
    SearchRequest,
    SourceInfo,
)
from .runtime import configure_musicdl_runtime
from .search_jobs import SearchJobManager
from .tasks import TaskManager
from . import upstream as upstream_module
from .upstream import latest_release, parse_semantic_version, read_lock


def installed_musicdl_version() -> str:
    try:
        return version("musicdl")
    except PackageNotFoundError:
        return "not installed"


def create_app(
    adapter: Optional[MusicDLAdapterLike] = None,
    token: str | None = None,
    download_dir: Optional[Path] = None,
    search_job_manager: SearchJobManager | None = None,
    event_logger: logging.Logger | None = None,
) -> FastAPI:
    diagnostics_started_at = time.monotonic()
    download_directory_was_configured = (
        download_dir is not None or bool(os.getenv("ENGINE_DOWNLOAD_DIR"))
    )
    download_dir = download_dir or os.getenv("ENGINE_DOWNLOAD_DIR") or Path("downloads")
    root_download_dir = Path(download_dir)
    logger = event_logger
    if logger is None:
        configure_logging()
        logger = logging.getLogger("musicdl-accessible")
    if not download_directory_was_configured:
        log_event(
            logger,
            "engine.download_directory_fallback",
            component="engine",
            action="use-default-download-directory",
            download_dir=str(root_download_dir.resolve()),
        )
    runtime_app_data = configure_musicdl_runtime()
    adapter_work_dir = runtime_app_data.parent / "search-work"
    adapter_work_dir.mkdir(parents=True, exist_ok=True)
    if adapter is None:
        from .musicdl_adapter import MusicDLAdapter

        selected_adapter = MusicDLAdapter(work_dir=adapter_work_dir)
    else:
        selected_adapter = adapter
    task_manager = TaskManager(
        selected_adapter,
        download_dir=root_download_dir,
        event_logger=logger,
    )
    if search_job_manager is None:
        search_job_manager = SearchJobManager(selected_adapter, event_logger=logger)
    runtime_proxy_configured = False
    settings = EngineSettings(
        enabled_sources=[source.id for source in selected_adapter.sources()],
        download_dir=str(root_download_dir),
    )
    if token is None:
        token = os.getenv("ENGINE_TOKEN")
    if not token:
        raise RuntimeError("Set ENGINE_TOKEN before starting the LAN engine.")

    log_event(
        logger,
        "engine.started",
        component="engine",
        state="started",
        source_count=len(selected_adapter.sources()),
    )
    app = FastAPI(
        title="musicdl Accessible Engine",
        version="0.1.0",
    )

    @app.exception_handler(EngineError)
    async def engine_error_handler(request: Request, error: EngineError):
        return JSONResponse(
            status_code=error.status_code,
            content={
                "detail": {
                    "code": error.code.value,
                    "message": error.message,
                    "details": error.details,
                }
            },
        )

    def authorized(
        x_engine_token: Annotated[str | None, Header()] = None,
    ) -> None:
        if x_engine_token != token:
            raise EngineError(
                EngineErrorCode.unauthorized,
                "Invalid engine token.",
            )

    @app.get("/upstream/check")
    def upstream_check(_: None = Depends(authorized)) -> dict:
        lock = read_lock(upstream_module.LOCK_PATH)
        current_version = lock.get("stable_version", "")
        project = lock.get("project", "CharlesPikachu/musicdl")
        try:
            release = latest_release(project)
            latest_version = str(release.get("version", ""))
            if latest_version and parse_semantic_version(latest_version) is None:
                raise ValueError("GitHub returned a non-semantic release version")
            error = None
        except Exception:
            release = {}
            latest_version = ""
            error = "上游版本检查失败。请检查网络或代理设置后重试。"

        if not latest_version and error is None:
            error = "上游返回的版本信息无法识别。请稍后重试或更新引擎。"

        return {
            "project": project,
            "current_version": current_version,
            "latest_version": latest_version,
            "update_available": bool(latest_version and latest_version != current_version),
            "release_url": release.get("html_url", ""),
            "error": error,
        }

    @app.get("/health", response_model=EngineInfo)
    def health(_: None = Depends(authorized)) -> EngineInfo:
        return EngineInfo(
            engine_version="0.1.0",
            api_version="v1",
            musicdl_version=installed_musicdl_version(),
        )

    @app.get("/diagnostics", response_model=DiagnosticsInfo)
    def diagnostics(_: None = Depends(authorized)) -> DiagnosticsInfo:
        diagnostics_info = build_diagnostics(
            musicdl_version=installed_musicdl_version(),
            download_dir=root_download_dir,
            search_work_dir=adapter_work_dir,
            sources=selected_adapter.sources(),
            started_at=diagnostics_started_at,
            log_directory=DEFAULT_LOG_FILE.parent,
            log_file_path=DEFAULT_LOG_FILE,
            proxy_configured=runtime_proxy_configured,
        )
        log_event(
            logger,
            "diagnostics.requested",
            component="diagnostics",
            action="return-diagnostics",
            log_directory=diagnostics_info.log_directory,
        )
        return diagnostics_info

    @app.get("/sources", response_model=list[SourceInfo])
    def sources(_: None = Depends(authorized)) -> list[SourceInfo]:
        return selected_adapter.sources()

    def normalize_search_failure(failure: dict) -> dict | None:
        record = dict(failure)
        code = str(record.get("code") or "")
        if code == "unknown_source_requested":
            return record

        try:
            category = ErrorCategory(code)
        except ValueError:
            code, message = normalize_failure(str(record.get("message") or ""))
        else:
            code = category.value
            message = normalize_failure(code)[1]
        if code == ErrorCategory.source_no_results.value:
            return None
        record["code"] = code
        record["message"] = message
        return record

    def resolve_search_sources(
        request_sources: list[str] | None,
    ) -> tuple[list[str] | None, list[str]]:
        if request_sources is None or len(request_sources) == 0:
            return None, []

        enabled_source_ids = {
            source.id
            for source in selected_adapter.sources()
            if source.enabled
        }
        resolved_sources: list[str] = []
        unknown_sources: list[str] = []
        seen: set[str] = set()
        for source_id in request_sources:
            if source_id in seen:
                continue
            seen.add(source_id)
            if source_id in enabled_source_ids:
                resolved_sources.append(source_id)
            else:
                unknown_sources.append(source_id)
        return resolved_sources, unknown_sources

    @app.put("/runtime/source-cookies", status_code=204)
    async def update_source_cookies(
        request: Request,
        _: None = Depends(authorized),
    ) -> Response:
        try:
            body = await request.json()
        except Exception:
            body = None
        if not isinstance(body, dict) or set(body) != {"cookies"} or not isinstance(body["cookies"], dict):
            raise EngineError(
                EngineErrorCode.invalid_request,
                "Cookie request format is invalid.",
            )

        cookies = body["cookies"]
        source_metadata = {
            source.id: source
            for source in selected_adapter.sources()
            if source.enabled and source.requires_cookie
        }
        if any(
            source not in source_metadata or not isinstance(cookie, str)
            for source, cookie in cookies.items()
        ):
            raise EngineError(
                EngineErrorCode.invalid_request,
                "Unsupported source Cookie.",
                {"supported_sources": sorted(source_metadata)},
            )

        selected_adapter.update_source_cookies(cookies)
        log_event(
            logger,
            "runtime.source_cookies_updated",
            component="runtime",
            action="replace-source-cookies",
            cookie_source_count=len(cookies),
        )
        return Response(status_code=204)

    @app.put("/runtime/proxy", status_code=204)
    async def update_proxy(
        request: Request,
        _: None = Depends(authorized),
    ) -> Response:
        nonlocal runtime_proxy_configured
        try:
            body = await request.json()
            proxy = parse_proxy_configuration(body)
        except Exception:
            raise EngineError(
                EngineErrorCode.invalid_request,
                "Proxy request format is invalid.",
            )

        selected_adapter.update_proxy(proxy)
        runtime_proxy_configured = proxy is not None
        log_event(
            logger,
            "runtime.proxy_updated",
            component="runtime",
            action="replace-proxy",
            proxy_configured=runtime_proxy_configured,
        )
        return Response(status_code=204)

    @app.post("/search")
    def search(request: SearchRequest, _: None = Depends(authorized)):
        requested_sources, unknown_sources = resolve_search_sources(request.sources)
        page = selected_adapter.search(
            request.keyword,
            request.limit_per_source,
            requested_sources,
        )
        response = page.response.model_copy(deep=True)
        response.failures.extend({
            "source": source_id,
            "code": "unknown_source_requested",
            "message": "Requested source is not enabled.",
        } for source_id in unknown_sources)
        response.failures = [
            normalized
            for normalized in (
                normalize_search_failure(failure)
                for failure in response.failures
            )
            if normalized is not None
        ]
        return response.model_dump()

    @app.post("/search-jobs", response_model=SearchJobCreated, status_code=202)
    def create_search_job(
        request: SearchRequest,
        _: None = Depends(authorized),
    ) -> SearchJobCreated:
        requested_sources, unknown_sources = resolve_search_sources(request.sources)
        return search_job_manager.start(
            request.keyword,
            request.limit_per_source,
            requested_sources,
            unknown_sources,
        )

    @app.get("/search-jobs/{search_job_id}", response_model=SearchJobStatus)
    def search_job(search_job_id: str, _: None = Depends(authorized)) -> SearchJobStatus:
        try:
            return search_job_manager.get(search_job_id)
        except KeyError as error:
            raise EngineError(
                EngineErrorCode.not_found,
                "Search job not found.",
            ) from error

    @app.post(
        "/search-jobs/{search_job_id}/cancel",
        response_model=SearchJobStatus,
        status_code=202,
    )
    def cancel_search_job(
        search_job_id: str,
        _: None = Depends(authorized),
    ) -> SearchJobStatus:
        try:
            return search_job_manager.cancel(search_job_id)
        except KeyError as error:
            raise EngineError(
                EngineErrorCode.not_found,
                "Search job not found.",
            ) from error

    @app.post("/downloads", response_model=DownloadTask)
    def create_download(
        request: DownloadRequest,
        _: None = Depends(authorized),
    ) -> DownloadTask:
        return task_manager.create(request)

    @app.get("/downloads", response_model=list[DownloadTask])
    def downloads(_: None = Depends(authorized)) -> list[DownloadTask]:
        task_manager.poll_once()
        return task_manager.list_tasks()

    @app.get("/downloads/{task_id}", response_model=DownloadTask)
    def download(task_id: str, _: None = Depends(authorized)) -> DownloadTask:
        task_manager.poll_once()
        return task_manager.get(task_id)

    @app.post("/downloads/{task_id}/cancel", response_model=DownloadTask)
    def cancel(task_id: str, _: None = Depends(authorized)) -> DownloadTask:
        return task_manager.cancel(task_id)

    @app.post("/downloads/{task_id}/retry", response_model=DownloadTask)
    def retry(task_id: str, _: None = Depends(authorized)) -> DownloadTask:
        return task_manager.retry(task_id)

    @app.get("/downloads/{task_id}/file")
    def download_file(task_id: str, _: None = Depends(authorized)):
        path = task_manager.file_path(task_id)
        return FileResponse(path, filename=path.name)

    @app.get("/settings", response_model=EngineSettings)
    def get_settings(_: None = Depends(authorized)) -> EngineSettings:
        return settings

    @app.put("/settings", response_model=EngineSettings)
    def put_settings(
        new_settings: EngineSettings,
        _: None = Depends(authorized),
    ) -> EngineSettings:
        nonlocal settings
        settings = new_settings
        log_event(
            logger,
            "settings.updated",
            component="settings",
            action="replace-settings",
            source_count=len(settings.enabled_sources),
            download_dir=settings.download_dir,
        )
        return settings

    @app.get("/events")
    def events(after_id: int = 0, _: None = Depends(authorized)):
        task_manager.poll_once()
        return {"events": task_manager.events(after_id=after_id)}

    return app


def main() -> None:
    import uvicorn

    uvicorn.run(
        "engine.app:create_app",
        factory=True,
        host="127.0.0.1",
        port=8765,
    )


if __name__ == "__main__":
    main()
