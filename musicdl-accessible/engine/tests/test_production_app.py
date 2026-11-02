import pytest
from fastapi.testclient import TestClient

from engine.app import create_app


def test_production_factory_uses_real_adapter_without_network(tmp_path, monkeypatch):
    monkeypatch.setenv("ENGINE_TOKEN", "production-token")
    app = create_app(download_dir=tmp_path / "downloads")
    with TestClient(app) as client:
        response = client.get("/health", headers={"X-Engine-Token": "production-token"})
    assert response.status_code == 200
    assert response.json()["status"] == "ok"


def test_production_factory_requires_token(tmp_path, monkeypatch):
    monkeypatch.delenv("ENGINE_TOKEN", raising=False)
    with pytest.raises(RuntimeError, match="ENGINE_TOKEN"):
        create_app(download_dir=tmp_path / "downloads")
