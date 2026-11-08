"""UTC rolling-file logging with central redaction."""

from __future__ import annotations

import logging
import time
from logging.handlers import RotatingFileHandler
from pathlib import Path
from typing import Any

from .redaction import redact_text

ENGINE_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_LOG_DIRECTORY = ENGINE_ROOT / ".musicdl-runtime" / "logs"
DEFAULT_LOG_FILE = DEFAULT_LOG_DIRECTORY / "musicdl-accessible.log"
ENGINE_LOGGER_NAME = "musicdl-accessible"
LOG_MAX_BYTES = 1048576
LOG_BACKUP_COUNT = 5


class RedactingFormatter(logging.Formatter):
    converter = time.gmtime

    """Format the complete record, including traceback, then centrally redact it."""

    def __init__(self) -> None:
        super().__init__(
            fmt=(
                "%(asctime)s %(levelname)s component=%(component)s "
                "event=%(event)s %(message)s"
            ),
            datefmt="%Y-%m-%dT%H:%M:%S",
        )

    def formatTime(  # noqa: N802 - required logging API
        self,
        record: logging.LogRecord,
        datefmt: str | None = None,
    ) -> str:
        return super().formatTime(record, datefmt) + "Z"

    def format(self, record: logging.LogRecord) -> str:
        return redact_text(super().format(record))


def configure_logging(
    *,
    log_directory: Path | None = None,
    logger_name: str = ENGINE_LOGGER_NAME,
) -> Path:
    """Install one exact UTF-8 rotating handler on the named logger."""
    directory = DEFAULT_LOG_DIRECTORY if log_directory is None else Path(log_directory)
    directory.mkdir(parents=True, exist_ok=True)
    log_path = directory / "musicdl-accessible.log"

    logger = logging.getLogger(logger_name)
    logger.setLevel(logging.INFO)
    logger.propagate = False
    for handler in list(logger.handlers):
        handler.close()
        logger.removeHandler(handler)

    handler = RotatingFileHandler(
        log_path,
        maxBytes=LOG_MAX_BYTES,
        backupCount=LOG_BACKUP_COUNT,
        encoding="utf-8",
    )
    handler.setFormatter(RedactingFormatter())
    logger.addHandler(handler)
    return log_path


def log_event(
    logger: logging.Logger | None,
    event: str,
    *,
    component: str = "engine",
    message: str = "",
    **context: Any,
) -> None:
    """Emit one sanitized event with only explicit safe fields."""
    if logger is None:
        return

    safe_context: dict[str, Any] = {
        key: redact_text(value) if isinstance(value, str) else value
        for key, value in context.items()
    }
    fields = " ".join(
        f"{redact_text(key)}={safe_context[key]}" for key in sorted(safe_context)
    )
    summary = redact_text(message)
    rendered = f"{summary} {fields}".strip()
    attributes: dict[str, Any] = {
        "component": redact_text(component),
        "event": redact_text(event),
        **safe_context,
    }
    logger.info(rendered, extra=attributes)
