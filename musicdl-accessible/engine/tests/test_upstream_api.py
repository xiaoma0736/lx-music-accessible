from fastapi.testclient import TestClient

import engine.app as app_module
from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

AUTH = {"X-Engine-Token": "test-token"}


def test_upstream_check_reports_update_availability(monkeypatch):
    monkeypatch.setattr(
        app_module,
        "read_lock",
        lambda path: {
            "project": "CharlesPikachu/musicdl",
            "stable_version": "2.14.0",
            "stable_source_tag": "v2.14.0",
        },
    )
    monkeypatch.setattr(
        app_module,
        "latest_release",
        lambda project: {"tag_name": "v2.15.0", "version": "2.15.0"},
    )
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/upstream/check", headers=AUTH)

    assert response.status_code == 200
    body = response.json()
    assert body["current_version"] == "2.14.0"
    assert body["latest_version"] == "2.15.0"
    assert body["update_available"] is True


def test_upstream_check_reads_real_upstream_lock(monkeypatch):
    monkeypatch.setattr(
        app_module,
        "latest_release",
        lambda project: {"tag_name": "v2.14.0", "version": "2.14.0"},
    )
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/upstream/check", headers=AUTH)

    assert response.status_code == 200
    body = response.json()
    assert body["current_version"] == "2.14.0"
    assert body["latest_version"] == "2.14.0"
    assert body["update_available"] is False


def test_upstream_check_ignores_non_semver_latest_release(monkeypatch):
    monkeypatch.setattr(
        app_module,
        "read_lock",
        lambda path: {
            "project": "CharlesPikachu/musicdl",
            "stable_version": "2.14.0",
            "stable_source_tag": "not tagged",
        },
    )
    monkeypatch.setattr(
        app_module,
        "latest_release",
        lambda project: {"tag_name": "clitools", "version": "", "html_url": "url"},
    )
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/upstream/check", headers=AUTH)

    assert response.status_code == 200
    body = response.json()
    assert body["current_version"] == "2.14.0"
    assert body["latest_version"] == ""
    assert body["update_available"] is False
    assert body["error"] == "latest upstream release has no comparable semantic version: clitools"


def test_upstream_check_returns_error_on_github_failure(monkeypatch):
    def raise_connection_error(project):
        raise ConnectionError("Network is unreachable")

    monkeypatch.setattr(app_module, "latest_release", raise_connection_error)
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/upstream/check", headers=AUTH)

    assert response.status_code == 200
    body = response.json()
    assert body["latest_version"] == ""
    assert body["update_available"] is False
    assert body["error"].startswith("Unable to reach GitHub:")
