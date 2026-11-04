from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app

AUTH = {"X-Engine-Token": "test-token"}


def test_environment_download_root_is_used(monkeypatch, tmp_path):
    monkeypatch.setenv("ENGINE_DOWNLOAD_DIR", str(tmp_path / "music"))
    app = create_app(adapter=FakeMusicDLAdapter(), token="test-token")
    client = TestClient(app)
    response = client.get("/settings", headers=AUTH)

    assert response.status_code == 200
    assert response.json()["download_dir"] == str(tmp_path / "music")
