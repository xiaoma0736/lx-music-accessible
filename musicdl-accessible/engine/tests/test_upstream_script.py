from pathlib import Path
import re
import subprocess
from shutil import which

import pytest

import scripts.check_upstream as upstream


REVIEW_COMMIT = "e5c3bd51b518642c24027921e63f482865809b61"
SYNC_SCRIPT = Path(__file__).resolve().parents[2] / "scripts" / "Sync-UpstreamMusicDL.ps1"
LOCK_UPDATER = Path(__file__).resolve().parents[2] / "scripts" / "Update-UpstreamLock.ps1"


def test_upstream_lock_fields_are_valid(monkeypatch):
    lock = upstream.read_lock(Path("UPSTREAM.md"))
    assert lock["project"] == "CharlesPikachu/musicdl"
    assert lock["stable_version"] == "2.14.0"
    assert lock["stable_source_tag"] == "not tagged"
    assert lock["commit"] == REVIEW_COMMIT
    assert lock["source_url"] == (
        "https://github.com/CharlesPikachu/musicdl/tree/" + REVIEW_COMMIT
    )
    assert lock["channel"] == "stable"
    monkeypatch.setattr(upstream, "latest_release", lambda project: "2.14.0")
    assert upstream.check_lock(lock) == []


def test_upstream_release_difference_is_reported(monkeypatch):
    lock = upstream.read_lock(Path("UPSTREAM.md"))
    monkeypatch.setattr(upstream, "latest_release", lambda project: "2.15.0")
    assert upstream.check_lock(lock) == [
        "upstream release 2.15.0 differs from stable lock 2.14.0"
    ]


def _run_lock_updater(lock_path: Path, *, tag_argument: str | None) -> None:
    powershell = which("powershell")
    assert powershell, "Windows PowerShell is required to test Update-UpstreamLock.ps1"
    command = [
        powershell,
        "-NoProfile",
        "-ExecutionPolicy",
        "Bypass",
        "-File",
        str(LOCK_UPDATER),
        "-LockPath",
        str(lock_path),
        "-Version",
        "2.14.0",
        "-Commit",
        REVIEW_COMMIT,
    ]
    if tag_argument is not None:
        command.extend(["-SourceTag", tag_argument])
    result = subprocess.run(command, capture_output=True, text=True, timeout=30)
    assert result.returncode == 0, result.stdout + result.stderr


def test_lock_updater_marks_untagged_version_with_commit_url(tmp_path):
    lock = tmp_path / "UPSTREAM.md"
    lock.write_text(
        "# Upstream lock\n\nKeep this rule.\n\n"
        "- Project: old/project\n"
        "- Stable version: 1.2.3\n"
        "- Stable source tag: not tagged\n"
        "- Commit: 0123456789abcdef0123456789abcdef01234567\n"
        "- Source URL: https://example.com/old\n"
        "- Last reviewed: 2001-02-03\n",
        encoding="utf-8",
    )

    _run_lock_updater(lock, tag_argument="not tagged")
    text = lock.read_text(encoding="utf-8")

    assert "Keep this rule." in text
    assert "- Stable source tag: not tagged" in text
    assert f"- Commit: {REVIEW_COMMIT}" in text
    assert (
        "- Source URL: https://github.com/CharlesPikachu/musicdl/tree/"
        + REVIEW_COMMIT
    ) in text


def test_lock_updater_uses_confirmed_tag_url(tmp_path):
    lock = tmp_path / "UPSTREAM.md"
    lock.write_text(
        "- Stable version: 1.2.3\n"
        "- Stable source tag: old\n"
        "- Commit: 0123456789abcdef0123456789abcdef01234567\n"
        "- Source URL: https://example.com/old\n",
        encoding="utf-8",
    )

    _run_lock_updater(lock, tag_argument="v1.2.3")
    text = lock.read_text(encoding="utf-8")

    assert "- Stable source tag: v1.2.3" in text
    assert "- Source URL: https://github.com/CharlesPikachu/musicdl/tree/v1.2.3" in text


def test_sync_script_isolates_pytest_base_and_checks_engine_artifacts():
    source = SYNC_SCRIPT.read_text(encoding="utf-8-sig")

    # pytest must write temporary session directories outside the engine checkout.
    assert "--basetemp" in source
    assert "pytest-of-*" in source
    assert ".pre-sync" in source
    assert ".tmp-sync" in source
    assert ".sync-upstream-home" in source
