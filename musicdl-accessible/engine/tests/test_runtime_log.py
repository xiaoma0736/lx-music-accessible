import os
import sys
from pathlib import Path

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


def test_configure_musicdl_runtime_redirects_global_log(monkeypatch):
    import engine
    from engine.runtime import configure_musicdl_runtime

    monkeypatch.delenv("WIN_PD_OVERRIDE_LOCAL_APPDATA", raising=False)
    redirected = configure_musicdl_runtime()
    expected = (
        Path(engine.__file__).resolve().parents[1]
        / ".musicdl-runtime"
        / "localappdata"
    )

    assert redirected == expected
    assert redirected.is_dir()
    assert os.environ["WIN_PD_OVERRIDE_LOCAL_APPDATA"] == str(expected)


def test_production_app_configures_musicdl_log_before_import(tmp_path, monkeypatch):
    import subprocess
    import sys

    monkeypatch.delenv("WIN_PD_OVERRIDE_LOCAL_APPDATA", raising=False)
    monkeypatch.setenv("ENGINE_TOKEN", "production-token")
    engine_root = Path(__file__).resolve().parents[1]
    code = "\n".join([
        "from engine.app import create_app",
        "create_app(download_dir=r'%s')" % str(tmp_path / "downloads"),
        "from musicdl.modules.utils.logger import LoggerHandle",
        "print(LoggerHandle.log_file_path)",
    ])
    result = subprocess.run(
        [sys.executable, "-c", code],
        cwd=engine_root,
        capture_output=True,
        text=True,
        timeout=30,
    )

    assert result.returncode == 0, result.stderr
    expected_root = engine_root / ".musicdl-runtime" / "localappdata"
    assert result.stdout.strip().startswith(str(expected_root))

