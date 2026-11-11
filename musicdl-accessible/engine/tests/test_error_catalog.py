import pytest

from engine.error_catalog import ErrorCategory, normalize_failure


EXPECTED = {
    ErrorCategory.network_unavailable: "网络连接不可用。请检查网络或代理设置后重试。",
    ErrorCategory.download_directory_access_denied: "下载目录访问被 Windows 拒绝。请在设置中选择其他目录。",
    ErrorCategory.engine_not_ready: "引擎尚未准备完成。请稍后重试或重启应用。",
    ErrorCategory.source_requires_cookie: "该音源需要 Cookie。请打开 Cookie 设置并填写有效 Cookie。",
    ErrorCategory.source_unavailable: "音源暂时不可用。可以稍后重试或选择其他音源。",
    ErrorCategory.source_no_results: "该关键词在此音源没有返回结果。",
    ErrorCategory.disk_space_low: "磁盘空间不足。请清理下载目录所在磁盘。",
    ErrorCategory.file_name_invalid: "文件名无效。请修改歌曲名称后重试。",
    ErrorCategory.file_not_available: "下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。",
    ErrorCategory.upstream_changed: "音源接口已变化。请更新引擎或选择其他音源。",
    ErrorCategory.unknown: "发生未分类错误。请重试；如果持续失败，请查看诊断信息。",
}


def test_error_category_has_exact_stable_values() -> None:
    assert [category.value for category in ErrorCategory] == [
        "network_unavailable",
        "download_directory_access_denied",
        "engine_not_ready",
        "source_requires_cookie",
        "source_unavailable",
        "source_no_results",
        "disk_space_low",
        "file_name_invalid",
        "file_not_available",
        "upstream_changed",
        "unknown",
    ]


@pytest.mark.parametrize(
    ("message", "expected"),
    [
        ("httpx.ConnectError: [Errno 11001] getaddrinfo failed", "network_unavailable"),
        ("TimeoutError: timed out after 30000 ms", "network_unavailable"),
        ("httpx.RemoteProtocolError: peer closed connection", "network_unavailable"),
        ("ConnectionError: connection refused", "network_unavailable"),
        ("PermissionError: [Errno 13] Permission denied", "download_directory_access_denied"),
        ("OSError: [WinError 5] Access is denied", "download_directory_access_denied"),
        ("OSError: [WinError 5] 拒绝访问", "download_directory_access_denied"),
        ("RuntimeError: engine is not ready", "engine_not_ready"),
        ("RuntimeError: musicdl not ready", "engine_not_ready"),
        ("HTTPError: 403 Forbidden; this source requires a valid Cookie", "source_requires_cookie"),
        ("SourceError: need login; Cookie is required", "source_requires_cookie"),
        ("SourceError: 该音源需要 Cookie", "source_requires_cookie"),
        ("HTTPError: 503 Service Unavailable", "source_unavailable"),
        ("HTTPError: 404 Not Found", "source_unavailable"),
        ("HTTPError: 418 I'm a teapot", "source_unavailable"),
        ("HTTPError: 400 Bad Request", "source_unavailable"),
        ("HTTPError: request failed", "source_unavailable"),
        ("HTTPError: 403", "source_unavailable"),
        ("SourceError: source unavailable", "source_unavailable"),
        ("SourceError: no results found", "source_no_results"),
        ("SourceError: 没有找到结果", "source_no_results"),
        ("OSError: [Errno 28] No space left on device", "disk_space_low"),
        ("OSError: disk full while writing output", "disk_space_low"),
        ("OSError: [WinError 123] The filename, directory name, or volume label syntax is incorrect", "file_name_invalid"),
        ("ValueError: invalid file name: song?.mp3", "file_name_invalid"),
        ("UpstreamChanged: selector no longer matches the response", "upstream_changed"),
        ("KeyError: 'song_name' after unexpected response format", "upstream_changed"),
        ("RuntimeError: something unrelated happened", "unknown"),
    ],
)
def test_normalize_failure_detects_key_examples(message: str, expected: ErrorCategory) -> None:
    code, action = normalize_failure(message)

    assert code == expected
    assert action == EXPECTED[expected]


@pytest.mark.parametrize(
    "message",
    [
        "HTTPError: 403 Cookie monster authentication failed",
        "RuntimeError: cookie settings are loading",
        "RuntimeError: filename contains [Errno 13]",
        "RuntimeError: upstream returned a large page",
        "RuntimeError: engine readiness is being checked",
        "KeyError: 'unrelated_cache_key'",
        "AttributeError: 'str' object has no attribute 'banana'",
        "RuntimeError: writing filename completed",
        "RuntimeError: query contains an illegal character",
    ],
)
def test_normalize_failure_avoids_category_false_positives(message: str) -> None:
    code, _ = normalize_failure(message)

    assert code != "source_requires_cookie"
    if "[Errno 13]" in message:
        assert code == "download_directory_access_denied"
    elif message.startswith("HTTPError: 403 Cookie monster"):
        assert code == "source_unavailable"
    else:
        assert code == "unknown"


def test_normalize_failure_never_exposes_credentials_or_stack_text() -> None:
    message = "\n".join([
        "Traceback (most recent call last):",
        '  File "engine.py", line 1, in search',
        "HTTPError: 403 Forbidden; Cookie session=secret-cookie",
        "Authorization: Bearer engine-secret",
        "password=proxy-secret",
    ])

    code, action = normalize_failure(message)

    assert code == "source_requires_cookie"
    assert action == EXPECTED[ErrorCategory.source_requires_cookie]
    for secret in ("secret-cookie", "engine-secret", "proxy-secret", "Authorization", "Traceback"):
        assert secret not in action


def test_every_catalog_message_is_actionable_chinese_text() -> None:
    for category in ErrorCategory:
        code, action = normalize_failure(category.value)

        assert code == category.value
        assert action == EXPECTED[category]
        assert action
        assert any(character in action for character in "。；，")
