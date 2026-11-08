import logging
import threading
from pathlib import Path

from engine.logging_setup import (
    DEFAULT_LOG_DIRECTORY,
    DEFAULT_LOG_FILE,
    LOG_BACKUP_COUNT,
    LOG_MAX_BYTES,
    configure_logging,
)


def close_handlers(logger):
    for handler in list(logger.handlers):
        handler.close()
        logger.removeHandler(handler)


def test_default_paths_use_engine_local_runtime():
    assert DEFAULT_LOG_DIRECTORY == Path(__file__).resolve().parents[1] / ".musicdl-runtime" / "logs"
    assert DEFAULT_LOG_DIRECTORY.name == "logs"
    assert DEFAULT_LOG_FILE.name == "musicdl-accessible.log"


def test_configure_logging_uses_exact_utf8_rotation_and_writes_redacted_text(tmp_path):
    name = "musicdl.test.logging"
    logger = logging.getLogger(name)
    close_handlers(logger)
    logger.propagate = False

    returned_path = configure_logging(log_directory=tmp_path, logger_name=name)

    handlers = [handler for handler in logger.handlers if hasattr(handler, "maxBytes")]
    assert returned_path == tmp_path / "musicdl-accessible.log"
    assert len(handlers) == 1
    handler = handlers[0]
    assert handler.maxBytes == 1048576
    assert LOG_MAX_BYTES == 1048576
    assert handler.backupCount == 5
    assert LOG_BACKUP_COUNT == 5
    assert handler.encoding.lower() == "utf-8"
    assert tmp_path.is_dir()

    logger.info(
        "started token=secret url=http://example.invalid/path?credential=secret Cookie: a=b",
        extra={"component": "engine", "event": "engine.started"},
    )
    handler.flush()
    text = returned_path.read_text(encoding="utf-8")
    assert "engine.started" in text
    assert "REDACTED" in text
    assert "secret" not in text
    assert "Cookie: REDACTED" in text
    assert text.endswith("\n")
    close_handlers(logger)


def test_formatter_uses_utc_and_rolls_over_exact_max_boundary(tmp_path):
    name = "musicdl.test.rotation"
    logger = logging.getLogger(name)
    close_handlers(logger)
    logger.propagate = False
    log_path = tmp_path / "musicdl-accessible.log"
    log_path.write_bytes(b"x" * 1048576)

    configure_logging(log_directory=tmp_path, logger_name=name)
    handler = [item for item in logger.handlers if hasattr(item, "maxBytes")][0]
    logger.info("边界中文", extra={"component": "engine", "event": "engine.started"})
    handler.flush()

    assert log_path.read_text(encoding="utf-8").endswith("边界中文\n")
    assert (tmp_path / "musicdl-accessible.log.1").stat().st_size == 1048576
    assert not list(tmp_path.glob("musicdl-accessible.log.[2-5]"))
    first_line = log_path.read_text(encoding="utf-8").splitlines()[0]
    assert first_line[10] == "T"
    assert " INFO " in first_line
    assert first_line.split()[0].endswith("Z")
    close_handlers(logger)


def test_concurrent_emits_are_complete_and_unique(tmp_path):
    name = "musicdl.test.concurrent"
    logger = logging.getLogger(name)
    close_handlers(logger)
    logger.propagate = False
    configure_logging(log_directory=tmp_path, logger_name=name)
    handler = logger.handlers[0]

    def emit(index):
        logger.info(
            "concurrent %s",
            index,
            extra={"component": "test", "event": f"test.{index}"},
        )

    threads = [threading.Thread(target=emit, args=(index,)) for index in range(200)]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()
    handler.flush()

    lines = (tmp_path / "musicdl-accessible.log").read_text(encoding="utf-8").splitlines()
    events = [line.split("event=", 1)[1].split()[0] for line in lines]
    assert len(lines) == 200
    assert set(events) == {f"test.{index}" for index in range(200)}
    close_handlers(logger)

def test_formatter_redacts_complete_exception_traceback(tmp_path):
    name = "musicdl.test.exception-redaction"
    logger = logging.getLogger(name)
    close_handlers(logger)
    logger.propagate = False
    configure_logging(log_directory=tmp_path, logger_name=name)

    try:
        raise RuntimeError(
            "token=trace-secret Cookie: a=cookie-secret "
            "https://example.invalid/file?sign=url-secret"
        )
    except RuntimeError as error:
        logger.error(
            "download failed",
            exc_info=error,
            extra={"component": "download", "event": "download.failed"},
        )
    logger.handlers[0].flush()

    text = (tmp_path / "musicdl-accessible.log").read_text(encoding="utf-8")
    assert "RuntimeError" in text
    assert "trace-secret" not in text
    assert "cookie-secret" not in text
    assert "url-secret" not in text
    close_handlers(logger)

def test_formatter_converter_is_utc():
    import time as time_module
    from engine.logging_setup import RedactingFormatter

    assert RedactingFormatter.converter is time_module.gmtime
