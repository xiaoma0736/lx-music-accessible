from enum import Enum


class ErrorCategory(str, Enum):
    network_unavailable = "network_unavailable"
    download_directory_access_denied = (
        "download_directory_access_denied"
    )
    engine_not_ready = "engine_not_ready"
    source_requires_cookie = "source_requires_cookie"
    source_unavailable = "source_unavailable"
    source_no_results = "source_no_results"
    disk_space_low = "disk_space_low"
    file_name_invalid = "file_name_invalid"
    file_not_available = "file_not_available"
    upstream_changed = "upstream_changed"
    unknown = "unknown"


_MESSAGES = {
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


def normalize_failure(message: str) -> tuple[str, str]:
    """Return a stable failure code and a safe, actionable Chinese message.

    The original text is deliberately not interpolated into the returned value:
    upstream exceptions can contain URLs, credentials, cookies, and stack traces.
    Engine logging/redaction is handled separately by the runtime-log task.
    """
    text = str(message).casefold().strip()
    try:
        direct_category = ErrorCategory(text)
    except ValueError:
        direct_category = None
    if direct_category is not None:
        return direct_category.value, _MESSAGES[direct_category]


    def contains(*values: str) -> bool:
        return any(value in text for value in values)

    if contains(
        "permissionerror",
        "[errno 13]",
        "access is denied",
        "拒绝访问",
        "winerror 5",
    ):
        category = ErrorCategory.download_directory_access_denied
    elif contains(
        "disk full",
        "no space left",
        "[errno 28]",
        "errno 28",
        "enospc",
    ):
        category = ErrorCategory.disk_space_low
    elif contains(
        "engine is not ready",
        "engine not ready",
        "musicdl not ready",
        "engine_not_ready",
    ):
        category = ErrorCategory.engine_not_ready
    elif "cookie" in text and contains(
        "need login",
        "login required",
        "requires cookie",
        "requires a valid cookie",
        "valid cookie",
        "cookie session",
        "cookie is required",
        "需要cookie",
        "需要 cookie",
        "需要登录",
    ):
        category = ErrorCategory.source_requires_cookie
    elif contains(
        "no result",
        "no results",
        "nothing found",
        "no songs",
        "没有找到",
        "未找到结果",
        "无结果",
    ):
        category = ErrorCategory.source_no_results
    elif contains(
        "connecterror",
        "connectionerror",
        "timeouterror",
        "remoteprotocolerror",
        "getaddrinfo",
        "network unreachable",
        "connection refused",
        "connection reset",
        "timed out",
        "timeout",
    ):
        category = ErrorCategory.network_unavailable
    elif "httperror" in text:
        category = ErrorCategory.source_unavailable
    elif contains(
        "upstream changed",
        "response format changed",
        "unexpected response format",
        "selector no longer matches",
        "parseerror",
        "接口已变更",
    ):
        category = ErrorCategory.upstream_changed
    elif contains(
        "source unavailable",
        "unavailable",
        "source blocked",
        "service unavailable",
    ):
        category = ErrorCategory.source_unavailable
    elif contains(
        "invalid file name",
        "invalid filename",
        "file name is invalid",
        "filename is invalid",
        "illegal character in file name",
        "illegal character in filename",
        "文件名包含非法字符",
        "[errno 22]",
        "errno 22",
        "winerror 123",
    ):
        category = ErrorCategory.file_name_invalid
    else:
        category = ErrorCategory.unknown

    return category.value, _MESSAGES[category]
