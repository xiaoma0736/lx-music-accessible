"""Central redaction for every engine log message and exception."""

from __future__ import annotations

import json
import re
from typing import Any

REDACTED = "REDACTED"

_TOKEN_KEY = (
    "(?:x[-_]?)?engine[-_]?token|access[-_]?token|refresh[-_]?token|"
    "api[-_]?token|token"
)
_PASSWORD_KEY = r"(?:proxy[-_]?|user[-_]?)?password"
_CREDENTIAL_KEY = _TOKEN_KEY + "|" + _PASSWORD_KEY
_AUTHORIZATION_KEY = r"proxy[-_]?authorization|authorization"
_LABELED_KEY = (
    r"(?<![A-Za-z0-9_-])(?P<key>[\"']?(?:"
    + _CREDENTIAL_KEY
    + r"|"
    + _AUTHORIZATION_KEY
    + r"|cookies?)[\"']?)\s*(?P<delimiter>[:=])\s*"
)
_LABEL = re.compile(_LABELED_KEY, re.IGNORECASE)
_URL = re.compile(r"\b[A-Za-z][A-Za-z0-9+.-]*://[^\s<>\"']+", re.IGNORECASE)
_URL_USERINFO_PASSWORD = re.compile(
    r"^(?P<scheme>[A-Za-z][A-Za-z0-9+.-]*://)"
    r"(?P<username>[^/@:\s]*):(?P<password>[^@/\s]+)@",
    re.IGNORECASE,
)
_QUERY_VALUE = re.compile(r"(?P<name>[^=&#]*)=(?P<value>[^&#]*)")
_NEXT_FIELD = re.compile(
    r"\s+(?=[A-Za-z][A-Za-z0-9+.-]*://"
    r"|[A-Za-z_][A-Za-z0-9_.-]*[ \t]*[=:][ \t]*\S)"
)
def _redact_query(query: str) -> str:
    return _QUERY_VALUE.sub(
        lambda item: item.group("name") + "=" + REDACTED,
        query,
    )


def _redact_url(text: str) -> str:
    def replace_url(match: re.Match[str]) -> str:
        url = match.group(0)
        before_query, separator, remainder = url.partition("?")
        if not separator:
            redacted_url = url
        else:
            query, fragment_separator, fragment = remainder.partition("#")
            redacted_url = before_query + "?" + _redact_query(query)
            if fragment_separator:
                redacted_url += fragment_separator + fragment

        return _URL_USERINFO_PASSWORD.sub(
            lambda item: item.group("scheme")
            + item.group("username")
            + ":"
            + REDACTED
            + "@",
            redacted_url,
        )

    return _URL.sub(replace_url, text)


def _normalized_key(key: str) -> str:
    return key.strip("\"'").lower().replace("_", "-")


def _label_kind(key: str) -> str:
    normalized = _normalized_key(key)
    if normalized in {"authorization", "proxy-authorization"}:
        return "authorization"
    if normalized in {"cookie", "cookies"}:
        return "cookie"
    if normalized.endswith("password"):
        return "password"
    if re.fullmatch(_TOKEN_KEY, normalized, re.IGNORECASE):
        return "token"
    return ""


def _redact_json_value(value: Any, parent_key: str = "") -> Any:
    kind = _label_kind(parent_key)
    if kind == "authorization":
        return REDACTED
    if kind in {"token", "password", "cookie"}:
        if isinstance(value, dict):
            return {
                child_key: _redact_json_value(child_value, parent_key)
                for child_key, child_value in value.items()
            }
        if isinstance(value, list):
            return [_redact_json_value(item, parent_key) for item in value]
        return REDACTED
    if isinstance(value, dict):
        return {
            child_key: _redact_json_value(child_value, child_key)
            for child_key, child_value in value.items()
        }
    if isinstance(value, list):
        return [_redact_json_value(item) for item in value]
    return value


def _balanced_end(text: str, start: int) -> int | None:
    pairs = {"[": "]", "{": "}"}
    closing_to_opening = {"]": "[", "}": "{"}
    depth = 0
    quote = ""
    escaped = False
    for index in range(start, len(text)):
        character = text[index]
        if quote:
            if escaped:
                escaped = False
            elif character == "\\":
                escaped = True
            elif character == quote:
                quote = ""
        elif character in {"'", '"'}:
            quote = character
        elif character in pairs:
            depth += 1
        elif character in closing_to_opening:
            depth -= 1
            if depth == 0:
                return index + 1
    return None


def _redact_json_text(text: str) -> str:
    pieces: list[str] = []
    cursor = 0
    index = 0
    while index < len(text):
        if text[index] not in "{[":
            index += 1
            continue
        end = _balanced_end(text, index)
        if end is None:
            index += 1
            continue
        candidate = text[index:end]
        try:
            value = json.loads(candidate)
        except (json.JSONDecodeError, ValueError):
            index += 1
            continue
        pieces.append(text[cursor:index])
        pieces.append(
            json.dumps(
                _redact_json_value(value),
                ensure_ascii=False,
                separators=(",", ":"),
            )
        )
        cursor = end
        index = end
    if not pieces:
        return text
    pieces.append(text[cursor:])
    return "".join(pieces)


def _quote_end(text: str, start: int) -> int:
    quote = text[start]
    index = start + 1
    while index < len(text):
        if text[index] == "\\":
            index += 2
            continue
        if text[index] == quote:
            return index + 1
        index += 1
    return len(text)


def _credential_value_end(text: str, start: int) -> int:
    if start >= len(text):
        return start

    opening = text[start]
    if opening in "{[":
        return _balanced_end(text, start) or len(text)
    if opening in {"'", '"'}:
        index = _quote_end(text, start)
        while index < len(text) and text[index] == ",":
            after_comma = index + 1
            while (
                after_comma < len(text)
                and text[after_comma].isspace()
                and text[after_comma] not in "\r\n"
            ):
                after_comma += 1
            if after_comma < len(text) and text[after_comma] in {"'", '"'}:
                segment_end = _quote_end(text, after_comma)
                lookahead = segment_end
                while lookahead < len(text) and text[lookahead].isspace():
                    lookahead += 1
                if lookahead < len(text) and text[lookahead] == ":":
                    break
                index = segment_end
                continue
            break
        return index

    index = start
    while index < len(text):
        character = text[index]
        if character in "\r\n;&]}":
            break
        if character.isspace():
            boundary = _NEXT_FIELD.match(text, index)
            if boundary:
                break
        index += 1
    return index


def _cookie_value_end(text: str, start: int) -> int:
    if start >= len(text):
        return start
    if text[start] in "{[":
        return _balanced_end(text, start) or len(text)
    index = start
    while index < len(text):
        if text[index] in "\r\n":
            break
        if text[index].isspace():
            prior = index
            while prior > 0 and text[prior - 1].isspace():
                prior -= 1
            follows_cookie_separator = prior > 0 and text[prior - 1] == ";"
            if not follows_cookie_separator and _NEXT_FIELD.match(text, index):
                break
        index += 1
    return index


def _authorization_value_end(text: str, start: int) -> int:
    if start >= len(text):
        return start
    if text[start] in "{[":
        return _balanced_end(text, start) or len(text)
    index = start
    while index < len(text):
        if text[index] in "\r\n":
            break
        if text[index].isspace() and _NEXT_FIELD.match(text, index):
            break
        index += 1
    return index


def _redact_scalar(value: str) -> str:
    stripped = value.strip()
    if (
        len(stripped) >= 2
        and stripped[0] == stripped[-1]
        and stripped[0] in {"'", '"'}
    ):
        return stripped[0] + REDACTED + stripped[-1]
    return REDACTED


def _split_composite(value: str) -> list[tuple[str, str]]:
    pieces: list[tuple[str, str]] = []
    start = 0
    quote = ""
    escaped = False
    depth = 0
    for index, character in enumerate(value):
        if quote:
            if escaped:
                escaped = False
            elif character == "\\":
                escaped = True
            elif character == quote:
                quote = ""
            continue
        if character in {"'", '"'}:
            quote = character
        elif character in "{[":
            depth += 1
        elif character in "]}":
            depth -= 1
        elif character == "," and depth == 0:
            pieces.append((value[start:index], ","))
            start = index + 1
    pieces.append((value[start:], ""))
    return pieces


def _redact_composite(value: str, kind: str = "token") -> str:
    stripped = value.strip()
    if stripped[:1] in "{[":
        try:
            parsed = json.loads(stripped)
        except (json.JSONDecodeError, ValueError):
            return REDACTED
        return json.dumps(
            _redact_json_value(parsed, kind),
            ensure_ascii=False,
            separators=(",", ":"),
        )

    rendered: list[str] = []
    for segment, separator in _split_composite(value):
        leading = len(segment) - len(segment.lstrip())
        trailing = len(segment) - len(segment.rstrip())
        body = segment.strip()
        rendered.append(
            segment[:leading] + (_redact_scalar(body) if body else "") +
            (segment[len(segment) - trailing:] if trailing else "")
        )
        rendered.append(separator)
    return "".join(rendered)


def _replace_labeled_value(
    text: str,
    match: re.Match[str],
    value: str,
) -> str:
    delimiter = match.group("delimiter")
    key = match.group("key")
    kind = _label_kind(key)
    if kind == "authorization":
        if len(value) >= 2 and value[0] == value[-1] and value[0] in {"'", '"'}:
            replacement = value[0] + REDACTED + value[-1]
        elif delimiter == "=":
            replacement = REDACTED
        else:
            replacement = " " + REDACTED
    elif kind == "cookie" and value.lstrip()[:1] in "{[":
        replacement = _redact_composite(value, kind)
    elif kind == "cookie":
        if len(value) >= 2 and value[0] == value[-1] and value[0] in {"'", '"'}:
            replacement = value[0] + REDACTED + value[-1]
        elif delimiter == "=":
            replacement = REDACTED
        else:
            replacement = " " + REDACTED
    else:
        replacement = _redact_composite(value, kind)
        if delimiter == ":" and not key.startswith(("\"", "'")):
            replacement = " " + replacement
    return key + delimiter + replacement


def _redact_labeled_values(text: str) -> str:
    pieces: list[str] = []
    cursor = 0
    for match in _LABEL.finditer(text):
        if match.start() < cursor:
            continue
        value_start = match.end()
        kind = _label_kind(match.group("key"))
        if kind == "authorization":
            value_end = _authorization_value_end(text, value_start)
        elif kind == "cookie":
            value_end = _cookie_value_end(text, value_start)
        else:
            value_end = _credential_value_end(text, value_start)
        value = text[value_start:value_end]
        pieces.append(text[cursor:match.start()])
        pieces.append(_replace_labeled_value(text, match, value))
        cursor = value_end
    if not pieces:
        return text
    pieces.append(text[cursor:])
    return "".join(pieces)


def redact_text(value: Any) -> str:
    """Return log-safe text for arbitrary, including malformed, input."""
    if value is None:
        return ""
    if isinstance(value, bytes):
        text = value.decode("utf-8", errors="replace")
    else:
        text = str(value)

    text = _redact_url(text)
    text = _redact_json_text(text)
    text = _redact_labeled_values(text)
    return text


def redact_exception(error: BaseException) -> str:
    """Return only a redacted exception type and message."""
    return redact_text(type(error).__name__ + ": " + str(error))
