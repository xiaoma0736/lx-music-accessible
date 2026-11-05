import engine.app as app_module

AUTH = {"X-Engine-Token": "test-token"}


def first_song(client):
    body = client.post("/search", json={"keyword": "hello"}, headers=AUTH).json()
    return body["results"]["MiguMusicClient"][0]


def test_health_requires_token(client):
    assert client.get("/health").status_code == 401
    assert client.get("/health", headers=AUTH).json()["musicdl_version"] == "2.14.0"


def test_search_limit_is_constrained_to_20(client):
    response = client.post(
        "/search",
        headers=AUTH,
        json={"keyword": "hello", "limit_per_source": 21},
    )

    assert response.status_code == 422


def test_health_reports_installed_musicdl_version(monkeypatch, client):
    monkeypatch.setattr(app_module, "installed_musicdl_version", lambda: "9.9.9")
    response = client.get("/health", headers=AUTH)

    assert response.status_code == 200
    assert response.json()["musicdl_version"] == "9.9.9"


def test_search_partial_failure(client):
    body = client.post("/search", json={"keyword": "hello"}, headers=AUTH).json()
    assert body["results"]["MiguMusicClient"][0]["downloadable"]
    assert body["failures"][0]["source"] == "QQMusicClient"


def test_download_lifecycle(client):
    song = first_song(client)
    created = client.post(
        "/downloads",
        json={"song_id": song["song_id"]},
        headers=AUTH,
    )
    assert created.status_code == 200
    task_id = created.json()["task_id"]
    task = {}
    for _ in range(100):
        task = client.get(f"/downloads/{task_id}", headers=AUTH).json()
        if task["status"] in {"completed", "failed"}:
            break
    assert task["status"] == "completed"
    file_response = client.get(f"/downloads/{task_id}/file", headers=AUTH)
    assert file_response.status_code == 200
    assert file_response.content == b"fake audio"


def test_unknown_song(client):
    response = client.post(
        "/downloads",
        json={"song_id": "missing"},
        headers=AUTH,
    )
    assert response.status_code == 404
    assert response.json()["detail"]["code"] == "not_found"


def test_settings_round_trip(client, tmp_path):
    payload = {
        "enabled_sources": ["MiguMusicClient"],
        "download_dir": str(tmp_path / "downloads"),
        "max_concurrent_downloads": 2,
        "request_timeout_seconds": 30,
    }
    response = client.put("/settings", json=payload, headers=AUTH)
    assert response.status_code == 200
    assert response.json()["enabled_sources"] == ["MiguMusicClient"]
