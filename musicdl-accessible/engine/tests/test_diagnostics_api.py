import shutil
import time

from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

AUTH = {"X-Engine-Token": "test-token"}
EXPECTED_FIELDS = [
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


class CookieCapableAdapter(FakeMusicDLAdapter):
    def sources(self):
        return [
            type(self).source("MiguMusicClient", False),
            type(self).source("QQMusicClient", True),
        ]

    @staticmethod
    def source(source_id, requires_cookie):
        from engine.models import SourceInfo

        return SourceInfo(
            id=source_id,
            display_name=source_id,
            requires_cookie=requires_cookie,
        )


def test_diagnostics_requires_authentication(tmp_path):
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as client:
        response = client.get("/diagnostics")

    assert response.status_code == 401


def test_diagnostics_returns_exact_contract_source_counts_and_versions(tmp_path):
    download_dir = tmp_path / "downloads"
    app = create_app(
        adapter=CookieCapableAdapter(),
        token="test-token",
        download_dir=download_dir,
    )
    with TestClient(app) as client:
        response = client.get("/diagnostics", headers=AUTH)

    assert response.status_code == 200
    body = response.json()
    assert list(body) == EXPECTED_FIELDS
    assert body["engine_version"] == "0.1.0"
    assert body["api_version"] == "v1"
    assert body["musicdl_version"]
    assert body["python_version"]
    assert body["python_executable"]
    assert body["platform"]
    assert body["engine_pid"] > 0
    assert body["engine_root"]
    assert body["download_directory"]
    assert body["search_work_directory"]
    assert body["upstream_project"] == "CharlesPikachu/musicdl"
    assert body["upstream_locked_version"] == "2.14.0"
    assert body["source_count"] == 2
    assert body["cookie_source_count"] == 1
    assert body["proxy_configured"] is False
    assert body["log_directory"].endswith(".musicdl-runtime\\logs")
    assert body["log_file_path"].endswith(
        ".musicdl-runtime\\logs\\musicdl-accessible.log"
    )


def test_diagnostics_reports_writable_directories_without_leaving_probe_files(tmp_path):
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as client:
        body = client.get("/diagnostics", headers=AUTH).json()

    assert body["download_directory_writable"] is True
    assert body["search_work_directory_writable"] is True
    download_files = list((tmp_path / "downloads").iterdir())
    search_files = list(__import__("pathlib").Path(body["search_work_directory"]).iterdir())
    assert not [path for path in download_files + search_files if path.name.startswith("musicdl-diagnostic-")]


def test_diagnostics_reports_false_when_download_probe_fails(tmp_path):
    download_dir = tmp_path / "downloads"
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=download_dir,
    )
    with TestClient(app) as client:
        shutil.rmtree(download_dir)
        body = client.get("/diagnostics", headers=AUTH).json()

    assert body["download_directory_writable"] is False


def test_diagnostics_uptime_is_nonnegative_and_monotonic(tmp_path):
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as client:
        first = client.get("/diagnostics", headers=AUTH).json()["engine_uptime_seconds"]
        time.sleep(0.02)
        second = client.get("/diagnostics", headers=AUTH).json()["engine_uptime_seconds"]

    assert isinstance(first, int)
    assert first >= 0
    assert second >= first


def test_diagnostics_does_not_expose_environment_or_credentials(tmp_path, monkeypatch):
    monkeypatch.setenv("ENGINE_TOKEN", "engine-token-secret")
    monkeypatch.setenv("HTTP_PROXY", "http://proxy-user:proxy-password@example.invalid")
    monkeypatch.setenv("DIAGNOSTIC_SECRET", "raw-environment-secret")
    app = create_app(
        adapter=FakeMusicDLAdapter(),
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as client:
        payload = client.get("/diagnostics", headers={
            **AUTH,
            "Authorization": "Bearer authorization-secret",
            "Cookie": "session=cookie-secret",
        })

    text = payload.text.lower()
    assert payload.status_code == 200
    for secret in [
        "engine-token-secret",
        "proxy-password",
        "raw-environment-secret",
        "authorization-secret",
        "cookie-secret",
    ]:
        assert secret not in text
