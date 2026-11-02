import pytest
from fastapi.testclient import TestClient

from engine.adapter import FakeMusicDLAdapter
from engine.app import create_app


@pytest.fixture()
def adapter():
    return FakeMusicDLAdapter()


@pytest.fixture()
def client(tmp_path, adapter):
    app = create_app(
        adapter=adapter,
        token="test-token",
        download_dir=tmp_path / "downloads",
    )
    with TestClient(app) as value:
        yield value
