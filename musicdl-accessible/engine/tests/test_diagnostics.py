from pathlib import Path

from engine import diagnostics
from engine.diagnostics import build_diagnostics, probe_directory_writability
from engine.models import SourceInfo


def source(source_id: str, requires_cookie: bool) -> SourceInfo:
    return SourceInfo(
        id=source_id,
        display_name=source_id,
        requires_cookie=requires_cookie,
    )


def test_build_diagnostics_uses_injected_monotonic_clock_and_source_metadata(
    tmp_path,
    monkeypatch,
):
    download_dir = tmp_path / "downloads"
    search_dir = tmp_path / "search-work"
    download_dir.mkdir()
    search_dir.mkdir()
    monkeypatch.setattr(
        diagnostics.upstream_module,
        "read_lock",
        lambda path: {"project": "CharlesPikachu/musicdl", "stable_version": "2.14.0"},
    )

    info = build_diagnostics(
        musicdl_version="2.14.0",
        download_dir=download_dir,
        search_work_dir=search_dir,
        sources=[source("MiguMusicClient", False), source("QQMusicClient", True)],
        started_at=100.25,
        now=123.7,
        monotonic=lambda: 999,
    )

    assert info.engine_uptime_seconds == 23
    assert info.download_directory == str(download_dir)
    assert info.search_work_directory == str(search_dir)
    assert info.download_directory_writable is True
    assert info.search_work_directory_writable is True
    assert info.upstream_project == "CharlesPikachu/musicdl"
    assert info.upstream_locked_version == "2.14.0"
    assert info.source_count == 2
    assert info.cookie_source_count == 1
    assert info.proxy_configured is False
    from engine.logging_setup import DEFAULT_LOG_FILE
    assert info.log_directory == str(DEFAULT_LOG_FILE.parent)
    assert info.log_file_path == str(DEFAULT_LOG_FILE)
    assert list(info.model_dump()) == [
        "engine_version",
        "api_version",
        "musicdl_version",
        "python_version",
        "python_executable",
        "platform",
        "engine_pid",
        "engine_uptime_seconds",
        "engine_root",
        "download_directory",
        "download_directory_writable",
        "search_work_directory",
        "search_work_directory_writable",
        "upstream_project",
        "upstream_locked_version",
        "source_count",
        "cookie_source_count",
        "proxy_configured",
        "log_directory",
        "log_file_path",
    ]


def test_uptime_never_becomes_negative_when_monotonic_time_moves_backwards(tmp_path):
    info = build_diagnostics(
        musicdl_version="not installed",
        download_dir=tmp_path,
        search_work_dir=tmp_path,
        sources=[],
        started_at=100,
        now=99,
        monotonic=lambda: 0,
    )

    assert info.engine_uptime_seconds == 0


def test_probe_creates_and_removes_one_unique_file(tmp_path):
    before = set(tmp_path.iterdir())

    assert probe_directory_writability(tmp_path) is True
    assert set(tmp_path.iterdir()) == before


def test_probe_returns_false_without_exceptions_for_invalid_or_missing_targets(tmp_path):
    missing = tmp_path / "missing"
    regular_file = tmp_path / "file.txt"
    regular_file.write_text("not a directory", encoding="utf-8")

    assert probe_directory_writability(missing) is False
    assert probe_directory_writability(regular_file) is False
    assert not missing.exists()
    assert regular_file.read_text(encoding="utf-8") == "not a directory"
