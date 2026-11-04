from pathlib import Path

import scripts.check_upstream as upstream


def test_upstream_lock_fields_are_valid(monkeypatch):
    lock = upstream.read_lock(Path("UPSTREAM.md"))
    assert lock["project"] == "CharlesPikachu/musicdl"
    assert lock["stable_version"] == "2.14.0"
    assert lock["stable_source_tag"] == "v2.14.0"
    assert lock["channel"] == "stable"
    monkeypatch.setattr(upstream, "latest_release", lambda project: "2.14.0")
    assert upstream.check_lock(lock) == []


def test_upstream_release_difference_is_reported(monkeypatch):
    lock = upstream.read_lock(Path("UPSTREAM.md"))
    monkeypatch.setattr(upstream, "latest_release", lambda project: "2.15.0")
    assert upstream.check_lock(lock) == [
        "upstream release 2.15.0 differs from stable lock 2.14.0"
    ]
