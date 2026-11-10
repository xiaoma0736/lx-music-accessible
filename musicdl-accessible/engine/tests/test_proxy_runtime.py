from fastapi.testclient import TestClient

from engine.app import create_app
from engine.models import SourceInfo, SearchResponse
from engine.musicdl_adapter import MusicDLAdapter, ProxyConfiguration, build_proxy_url
from test_event_logging import make_logger

AUTH = {"X-Engine-Token": "test-token"}
SYNTHETIC_HOST = "proxy.example.invalid"
SYNTHETIC_USERNAME = "SYNTHETIC-PROXY-USER-7303"
SYNTHETIC_PASSWORD = "SYNTHETIC-PROXY-PASSWORD-7304"


class ProxyAdapter:
    def __init__(self):
        self.proxy = None

    def sources(self):
        return [SourceInfo(id="MiguMusicClient", display_name="咪咕音乐", enabled=True)]

    def update_proxy(self, proxy):
        self.proxy = proxy

    def search(self, keyword, limit_per_source=5, sources=None):
        del keyword, limit_per_source, sources
        return SearchResponse(keyword="", results={}, failures=[])

    def get_record(self, song_id):
        raise KeyError(song_id)

    def start_download(self, record, task_id, download_dir):
        raise NotImplementedError


def make_client(tmp_path, adapter, event_logger=None):
    app = create_app(
        adapter=adapter,
        token="test-token",
        download_dir=tmp_path / "downloads",
        event_logger=event_logger,
    )
    return TestClient(app)


def valid_body(mode="http", host=SYNTHETIC_HOST, port=8080):
    return {
        "mode": mode,
        "host": host,
        "port": port,
        "username": SYNTHETIC_USERNAME,
        "password": SYNTHETIC_PASSWORD,
    }


def test_proxy_route_requires_authentication_without_echoing_credentials(tmp_path):
    with make_client(tmp_path, ProxyAdapter()) as client:
        response = client.put("/runtime/proxy", json=valid_body())

    assert response.status_code == 401
    assert SYNTHETIC_USERNAME not in response.text
    assert SYNTHETIC_PASSWORD not in response.text


def test_proxy_route_accepts_configuration_without_echoing_it_and_reports_boolean_only(tmp_path):
    adapter = ProxyAdapter()
    with make_client(tmp_path, adapter) as client:
        response = client.put("/runtime/proxy", headers=AUTH, json=valid_body("socks5", port=1080))
        diagnostics = client.get("/diagnostics", headers=AUTH).json()

    assert response.status_code == 204
    assert response.text == ""
    assert adapter.proxy is not None
    assert adapter.proxy.mode == "socks5"
    assert adapter.proxy.host == SYNTHETIC_HOST
    assert adapter.proxy.port == 1080
    assert adapter.proxy.username == SYNTHETIC_USERNAME
    assert adapter.proxy.password == SYNTHETIC_PASSWORD
    assert diagnostics["proxy_configured"] is True
    assert set(diagnostics) == {
        "engine_version", "api_version", "musicdl_version", "python_version",
        "python_executable", "platform", "engine_pid", "engine_uptime_seconds",
        "engine_root", "download_directory", "download_directory_writable",
        "search_work_directory", "search_work_directory_writable", "upstream_project",
        "upstream_locked_version", "source_count", "cookie_source_count",
        "proxy_configured", "log_directory", "log_file_path",
    }
    for value in [SYNTHETIC_HOST, SYNTHETIC_USERNAME, SYNTHETIC_PASSWORD, "1080"]:
        assert value not in str(diagnostics)


def test_proxy_route_none_clears_memory_state_without_echoing_previous_values(tmp_path):
    adapter = ProxyAdapter()
    with make_client(tmp_path, adapter) as client:
        client.put("/runtime/proxy", headers=AUTH, json=valid_body())
        response = client.put("/runtime/proxy", headers=AUTH, json={"mode": "none"})
        diagnostics = client.get("/diagnostics", headers=AUTH).json()

    assert response.status_code == 204
    assert response.text == ""
    assert adapter.proxy is None
    assert diagnostics["proxy_configured"] is False


def test_proxy_route_rejects_invalid_contracts_without_echoing_credentials(tmp_path):
    adapter = ProxyAdapter()
    invalid_bodies = [
        {"mode": "ftp", "host": SYNTHETIC_HOST, "port": 8080},
        {"mode": "http", "host": "", "port": 8080},
        {"mode": "socks5", "host": SYNTHETIC_HOST, "port": 0},
        {"mode": "socks5", "host": SYNTHETIC_HOST, "port": 65536},
        {"mode": "socks5", "host": SYNTHETIC_HOST, "port": True},
        {"mode": "socks5", "host": SYNTHETIC_HOST, "port": "1080"},
        {"mode": "http", "host": SYNTHETIC_HOST, "port": 8080, "unexpected": "value"},
    ]
    with make_client(tmp_path, adapter) as client:
        responses = [
            client.put("/runtime/proxy", headers=AUTH, json=body)
            for body in invalid_bodies
        ]

    assert [response.status_code for response in responses] == [422] * len(responses)
    assert all(response.json()["detail"]["code"] == "invalid_request" for response in responses)
    assert all(
        SYNTHETIC_HOST not in response.text
        and SYNTHETIC_USERNAME not in response.text
        and SYNTHETIC_PASSWORD not in response.text
        for response in responses
    )
    assert adapter.proxy is None


def test_proxy_update_logs_boolean_only(tmp_path):
    logger, handler = make_logger("musicdl.test.proxy.runtime")
    with make_client(tmp_path, ProxyAdapter(), event_logger=logger) as client:
        client.put("/runtime/proxy", headers=AUTH, json=valid_body())

    event = next(record for record in handler.records if record.event == "runtime.proxy_updated")
    assert event.proxy_configured is True
    rendered = handler.text()
    assert SYNTHETIC_HOST not in rendered
    assert SYNTHETIC_USERNAME not in rendered
    assert SYNTHETIC_PASSWORD not in rendered
    assert "http://" not in rendered
    assert "socks5://" not in rendered


class EmptyClient:
    source = "NeteaseMusicClient"

    def search(self, keyword, **kwargs):
        return {self.source: []}


def test_adapter_invalidates_cached_clients_and_passes_proxy_to_factory(tmp_path):
    clients = []
    proxy_kwargs = []

    def factory(source, work_dir, search_size, **kwargs):
        client = EmptyClient()
        clients.append(client)
        proxy_kwargs.append(kwargs.get("proxy"))
        return client

    adapter = MusicDLAdapter(
        enabled_sources=["NeteaseMusicClient"],
        work_dir=tmp_path,
        client_factory=factory,
    )
    adapter.search("first")
    adapter.search("second")
    proxy = ProxyConfiguration(
        mode="http",
        host=SYNTHETIC_HOST,
        port=8080,
        username=SYNTHETIC_USERNAME,
        password=SYNTHETIC_PASSWORD,
    )
    adapter.update_proxy(proxy)
    adapter.search("third")

    assert len(clients) == 2
    assert proxy_kwargs == [None, proxy]
    assert adapter.proxy_configured is True


def test_adapter_can_clear_proxy_and_proxy_url_encodes_credentials_safely():
    proxy = ProxyConfiguration(
        mode="socks5",
        host=SYNTHETIC_HOST,
        port=1080,
        username="user@example",
        password="p@ss:word/+=",
    )
    url = build_proxy_url(proxy)
    cleared = MusicDLAdapter()
    cleared.update_proxy(ProxyConfiguration.none())

    assert url == "socks5://user%40example:p%40ss%3Aword%2F%2B%3D@proxy.example.invalid:1080"
    assert cleared.proxy_configured is False


def test_build_musicdl_client_boundary_supplies_http_and_https_request_proxies(tmp_path, monkeypatch):
    captured = {}

    class CapturingMusicClient:
        def __init__(self, **kwargs):
            captured.update(kwargs)

    import engine.musicdl_adapter as adapter_module

    monkeypatch.setattr(
        "musicdl.musicdl.MusicClient",
        CapturingMusicClient,
    )
    proxy = ProxyConfiguration(mode="http", host=SYNTHETIC_HOST, port=8080)
    adapter_module.build_musicdl_client(
        "MiguMusicClient",
        tmp_path,
        5,
        proxy=proxy,
    )

    overrides = captured["requests_overrides"]["MiguMusicClient"]
    assert overrides["proxies"]["http"] == "http://proxy.example.invalid:8080"
    assert overrides["proxies"]["https"] == "http://proxy.example.invalid:8080"


def test_socks5_requests_dependency_is_available_for_configured_proxy_urls():
    import socks

    assert socks.PROXY_TYPE_SOCKS5 > 0
