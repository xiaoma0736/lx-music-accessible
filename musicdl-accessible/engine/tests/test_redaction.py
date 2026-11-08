import json
import logging
import re
from uuid import uuid4

import pytest

from engine.redaction import redact_text

SECRETS = [
    "super-secret-token",
    "cookie-secret",
    "authorization-secret",
    "password=cookie-secret",
    "refresh-secret",
]


def test_redacts_token_assignments_without_losing_field_names():
    text = "engine token=super-secret-token access_token:refresh-secret token=another-secret"

    redacted = redact_text(text)

    assert "token=REDACTED" in redacted
    assert "access_token: REDACTED" in redacted
    assert "token=another-secret" not in redacted
    for secret in SECRETS[:1] + ["refresh-secret", "another-secret"]:
        assert secret not in redacted


def test_redacts_url_query_values_while_preserving_parameter_names():
    text = "fetch https://example.invalid/songs?a=token-secret&sig=abc123&empty=&x=1#fragment"

    redacted = redact_text(text)

    assert redacted == "fetch https://example.invalid/songs?a=REDACTED&sig=REDACTED&empty=REDACTED&x=REDACTED#fragment"
    assert "token-secret" not in redacted
    assert "abc123" not in redacted


def test_redacts_cookie_and_authorization_headers_and_json_bodies():
    text = (
        "Authorization: Bearer authorization-secret\r\n"
        "authorization=basic abcdef\r\n"
        "Cookie: session=cookie-secret; other=password-cookie\r\n"
        '{"Cookie":"a=cookie-secret","cookies":{"qq":"cookie-secret"},"Authorization":"Bearer token"}'
    )

    redacted = redact_text(text)

    assert "authorization-secret" not in redacted
    assert "cookie-secret" not in redacted
    assert "password-cookie" not in redacted
    assert "abcdef" not in redacted
    assert re.search(r"(?i)authorization:\s*REDACTED", redacted)
    assert re.search(r"(?i)cookie:\s*REDACTED", redacted)


def test_handles_malformed_and_non_string_input_defensively():
    assert redact_text(None) == ""
    assert redact_text(123) == "123"
    malformed = "http://example.invalid/?%zz&=&=value&token=secret"
    redacted = redact_text(malformed)
    assert "secret" not in redacted
    assert "=value" not in redacted
    assert "token" in redacted.lower()


def test_redacts_repeated_and_mixed_case_credentials():
    redacted = redact_text(
        "TOKEN=one&url=http://x.invalid/a?b=two COOKIE:three Authorization:Four"
    )
    assert redacted == "TOKEN=REDACTED&url=http://x.invalid/a?b=REDACTED COOKIE: REDACTED Authorization: REDACTED"
    for secret in ["one", "two", "three", "Four"]:
        assert secret not in redacted


def test_redaction_replaces_values_not_only_hides_them():
    assert redact_text("Cookie: a=b") == "Cookie: REDACTED"
    assert redact_text("Authorization: Bearer x") == "Authorization: REDACTED"
    assert redact_text("https://a.invalid/p?name=value") == "https://a.invalid/p?name=REDACTED"

def test_redacts_multiword_token_values_until_the_next_field_or_line():
    redacted = redact_text("token: alpha beta gamma\nnext=field")

    assert redacted == "token: REDACTED\nnext=field"
    for secret in ["alpha", "beta", "gamma"]:
        assert secret not in redacted

def test_redacts_every_value_in_a_cookie_body_object():
    redacted = redact_text('{"cookies":{"qq":"qq-secret","netease":"netease-secret"}}')

    assert json.loads(redacted) == {
        "cookies": {"qq": "REDACTED", "netease": "REDACTED"}
    }
    assert "qq-secret" not in redacted
    assert "netease-secret" not in redacted

def test_redacts_every_value_in_a_cookie_body_array():
    redacted = redact_text('{"cookies":["qq-secret","netease-secret"]}')

    assert "qq-secret" not in redacted
    assert "netease-secret" not in redacted


def test_redacts_token_values_in_json_payloads():
    payloads = [
        '{"token":"json-token-secret"}',
        '{"X-Engine-Token":"json-token-secret"}',
    ]

    for payload in payloads:
        redacted = redact_text(payload)

        assert redacted == payload.replace("json-token-secret", "REDACTED")
        assert "json-token-secret" not in redacted
        assert "token" in redacted.lower()


def test_redacts_credentials_in_nested_authorization_representations():
    payloads = [
        'Authorization=[{"scheme":"Bearer","parameter":"authorization-secret"}]',
        '{"Authorization":[{"scheme":"Bearer","parameter":"authorization-secret"}]}',
        'Authorization = [ { scheme : "Bearer", parameter : "authorization-secret" } ]',
    ]

    for payload in payloads:
        redacted = redact_text(payload)

        assert "authorization-secret" not in redacted
        assert "Bearer" not in redacted
        assert "Authorization" in redacted
        assert "REDACTED" in redacted


def test_redacts_proxy_password_assignments_and_url_userinfo():
    samples = [
        "password=proxy-password",
        "proxy_password=proxy-password",
        "http://proxy-user:proxy-password@example.invalid:8080",
        "socks5://proxy-user:proxy-password@example.invalid:1080",
    ]

    redacted_samples = [redact_text(sample) for sample in samples]

    assert redacted_samples[0] == "password=REDACTED"
    assert redacted_samples[1] == "proxy_password=REDACTED"
    assert redacted_samples[2] == "http://proxy-user:REDACTED@example.invalid:8080"
    assert redacted_samples[3] == "socks5://proxy-user:REDACTED@example.invalid:1080"
    for redacted in redacted_samples:
        assert "proxy-password" not in redacted


def test_redacts_proxy_credentials_in_nested_representations():
    payload = (
        '{"proxy":{"username":"proxy-user","password":"proxy-password",'
        '"url":"http://proxy-user:proxy-password@example.invalid:8080"}}'
    )

    redacted = redact_text(payload)

    assert redacted == (
        '{"proxy":{"username":"proxy-user","password":"REDACTED",'
        '"url":"http://proxy-user:REDACTED@example.invalid:8080"}}'
    )
    assert "proxy-password" not in redacted
    assert '"username":"proxy-user"' in redacted


def test_redacts_every_composite_and_repeated_credential_segment():
    samples = [
        ('token=["one-token-secret","two-token-secret"]',
         'token=["REDACTED","REDACTED"]'),
        ('password=["one-password-secret","two-password-secret"]',
         'password=["REDACTED","REDACTED"]'),
        ('token=one-token-secret,two-token-secret',
         'token=REDACTED,REDACTED'),
        ('password="one-password-secret", "two-password-secret"',
         'password="REDACTED", "REDACTED"'),
        ('token=one-token-secret token=two-token-secret',
         'token=REDACTED token=REDACTED'),
    ]

    for source, expected in samples:
        assert redact_text(source) == expected

    for source, _ in samples:
        redacted = redact_text(source)
        assert 'one-token-secret' not in redacted
        assert 'two-token-secret' not in redacted
        assert 'one-password-secret' not in redacted
        assert 'two-password-secret' not in redacted


def test_redacts_every_nested_scalar_under_a_json_credential_key():
    source = '{"password":{"one":"one-password-secret","two":"two-password-secret"}}'

    redacted = redact_text(source)

    assert redacted == (
        '{"password":{"one":"REDACTED","two":"REDACTED"}}'
    )
    assert json.loads(redacted) == {
        'password': {'one': 'REDACTED', 'two': 'REDACTED'}
    }


def test_redacts_every_value_in_deeply_nested_cookie_json():
    source = (
        '{"Cookie":{"session":"one-cookie-secret",'
        '"metadata":{"value":"two-cookie-secret"}}}'
    )

    redacted = redact_text(source)

    assert redacted == (
        '{"Cookie":{"session":"REDACTED",'
        '"metadata":{"value":"REDACTED"}}}'
    )
    parsed = json.loads(redacted)
    assert parsed['Cookie']['metadata']['value'] == 'REDACTED'
    assert 'one-cookie-secret' not in redacted
    assert 'two-cookie-secret' not in redacted


def test_redacts_proxy_authorization_like_authorization():
    direct_samples = [
        ('Proxy-Authorization: Bearer proxy-auth-secret',
         'Proxy-Authorization: REDACTED'),
        ('Proxy-Authorization: Basic cHJveHk=',
         'Proxy-Authorization: REDACTED'),
        ('proxy-authorization=token proxy-token-secret',
         'proxy-authorization=REDACTED'),
    ]
    for source, expected in direct_samples:
        assert redact_text(source) == expected

    malformed = (
        'Proxy-Authorization = [ { scheme : "Bearer", '
        'parameter : "proxy-auth-secret" } ]'
    )
    redacted = redact_text(malformed)
    assert 'proxy-auth-secret' not in redacted
    assert 'Bearer' not in redacted
    assert 'Proxy-Authorization' in redacted
    assert 'REDACTED' in redacted


def test_rotating_formatter_redacts_proxy_authorization(tmp_path):
    from engine.logging_setup import configure_logging

    log_directory = tmp_path / "logs"
    configure_logging(log_directory=log_directory, logger_name="musicdl.test.proxy-auth")
    logger = logging.getLogger("musicdl.test.proxy-auth")
    logger.info(
        "proxy call Proxy-Authorization: Bearer proxy-auth-secret",
        extra={"component": "network", "event": "network.proxy"},
    )
    logger.handlers[0].flush()
    text = (log_directory / "musicdl-accessible.log").read_text(encoding="utf-8")

    assert "Proxy-Authorization: Bearer proxy-auth-secret" not in text
    assert "proxy-auth-secret" not in text
    assert "network.proxy" in text
    assert "Proxy-Authorization: REDACTED" in text
    for handler in list(logger.handlers):
        handler.close()
        logger.removeHandler(handler)


def test_credential_redaction_preserves_following_safe_structure():
    samples = [
        (
            'password=proxy-password https://example.invalid:8080/path safe=keep',
            'password=REDACTED https://example.invalid:8080/path safe=keep',
        ),
        (
            'token=secret https://safe.invalid/a safe=keep',
            'token=REDACTED https://safe.invalid/a safe=keep',
        ),
    ]

    for source, expected in samples:
        assert redact_text(source) == expected


def test_composite_credential_redaction_preserves_json_structure():
    sources = [
        '{"token":["one-token-secret","two-token-secret"]}',
        '{"password":["one-password-secret","two-password-secret"]}',
        '{"password":{"one":"one-password-secret","two":"two-password-secret"}}',
    ]

    for source in sources:
        redacted = redact_text(source)
        parsed = json.loads(redacted)
        assert 'one-token-secret' not in redacted
        assert 'two-token-secret' not in redacted
        assert 'one-password-secret' not in redacted
        assert 'two-password-secret' not in redacted
        credential = parsed.get('token', parsed.get('password'))
        if isinstance(credential, list):
            assert credential == ['REDACTED', 'REDACTED']
        else:
            assert list(credential.values()) == ['REDACTED', 'REDACTED']


def test_authorization_redaction_preserves_following_safe_field():
    source = (
        'Proxy-Authorization: Bearer proxy-auth-secret '
        'https://safe.invalid/a safe=keep'
    )

    redacted = redact_text(source)

    assert redacted == (
        'Proxy-Authorization: REDACTED '
        'https://safe.invalid/a safe=keep'
    )


def test_cookie_redaction_preserves_following_safe_fields_and_url():
    samples = [
        (
            'Cookie: session=final-cookie-secret safe=keep',
            'Cookie: REDACTED safe=keep',
        ),
        (
            'Cookie: session=final-cookie-secret https://safe.invalid/a safe=keep',
            'Cookie: REDACTED https://safe.invalid/a safe=keep',
        ),
    ]

    for source, expected in samples:
        redacted = redact_text(source)

        assert redacted == expected
        assert 'final-cookie-secret' not in redacted


def test_redacting_formatter_preserves_safe_text_after_cookie():
    from engine.logging_setup import RedactingFormatter

    samples = [
        (
            'Cookie: session=final-cookie-secret safe=keep',
            'Cookie: REDACTED safe=keep',
        ),
        (
            'Cookie: session=final-cookie-secret https://safe.invalid/a safe=keep',
            'Cookie: REDACTED https://safe.invalid/a safe=keep',
        ),
    ]
    formatter = RedactingFormatter()

    for source, expected in samples:
        record = logging.LogRecord(
            name='musicdl.test.cookie',
            level=logging.INFO,
            pathname='',
            lineno=0,
            msg=source,
            args=None,
            exc_info=None,
        )
        record.component = 'network'
        record.event = 'network.cookie'

        formatted = formatter.format(record)

        assert formatted.endswith(expected)
        assert 'final-cookie-secret' not in formatted
