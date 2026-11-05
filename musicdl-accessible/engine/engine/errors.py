from enum import Enum
from typing import Any, Optional
from fastapi import status


class EngineErrorCode(str, Enum):
    unauthorized = "unauthorized"
    invalid_request = "invalid_request"
    not_found = "not_found"
    source_search_failed = "source_search_failed"
    download_start_failed = "download_start_failed"
    task_not_cancellable = "task_not_cancellable"
    file_not_available = "file_not_available"
    engine_unavailable = "engine_unavailable"


STATUS_BY_CODE = {
    EngineErrorCode.unauthorized: status.HTTP_401_UNAUTHORIZED,
    EngineErrorCode.invalid_request: status.HTTP_422_UNPROCESSABLE_CONTENT,
    EngineErrorCode.not_found: status.HTTP_404_NOT_FOUND,
    EngineErrorCode.source_search_failed: status.HTTP_207_MULTI_STATUS,
    EngineErrorCode.download_start_failed: status.HTTP_502_BAD_GATEWAY,
    EngineErrorCode.task_not_cancellable: status.HTTP_409_CONFLICT,
    EngineErrorCode.file_not_available: status.HTTP_409_CONFLICT,
    EngineErrorCode.engine_unavailable: status.HTTP_503_SERVICE_UNAVAILABLE,
}


class EngineError(Exception):
    def __init__(
        self,
        code: EngineErrorCode,
        message: str,
        details: Optional[dict[str, Any]] = None,
    ):
        self.code = code
        self.message = message
        self.details = details or {}
        self.status_code = STATUS_BY_CODE[code]
        super().__init__(message)
