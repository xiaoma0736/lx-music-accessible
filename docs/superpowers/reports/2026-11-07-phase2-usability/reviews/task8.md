# Task 8 independent final re-review: optional encrypted proxy configuration

- Commit under review: `df59025dde19c7f6a0949f919214a18372d9bcf5`
- Parent: `9f33a84`
- Reviewer verdict: **SPEC APPROVED**
- Quality verdict: **QUALITY APPROVED**
- Findings: **0 Critical, 0 Important, 0 Minor**

## Resolution of prior findings

### Prior Important — encoded proxy userinfo could survive the API-client boundary

Resolved. `EngineClient.SelectSensitiveProxyValues` now derives raw, `Uri.EscapeDataString`, and `Uri.UnescapeDataString` username/password variants; raw and encoded userinfo pairs; complete credential URLs; the host/port authority; individual components; and the configured scheme. It passes that set into `PutWithoutResponseBodyAsync`, which redacts the response body before constructing either synthetic or conforming `EngineApiException` text.

A fresh synthetic nonconforming 409 matrix exercised HTTP and SOCKS5 through both the direct `EngineClient` exception and `MainPresenter`/view surface. Each response deliberately contained raw, percent-encoded, decoded, individual-component, userinfo-pair, authority, and complete HTTP/SOCKS5 URL forms. All 4 request paths passed; no tested form appeared in direct exception messages or presenter status/error text. The presenter remained non-busy after failure.

The added API regression covers both encoded HTTP and SOCKS5 URLs with `@` credentials, and the presenter regression independently verifies that an `EngineApiException` containing both encoded URLs cannot reach status/error surfaces.

### Prior Minor — Proxy menu remained enabled while presenter was busy

Resolved. `MainForm` stores the `ProxySettings` menu item and `UpdateActionMenuState` sets `_proxySettingsMenu.Enabled = !_isBusy`, matching Cookie settings and diagnostics. The focused UI test blocks a connection operation, verifies the Proxy and Cookie menus are disabled, verifies keyboard focus remains on keyword, then verifies both menus and keyword focus recover after completion. The focused test passed.

## Security and privacy re-check

- Proxy persistence adds only `EncryptedProxyConfiguration` to settings; successful save stores DPAPI output and never a plaintext host, username, password, or URL.
- `ProtectedSettings.ProtectProxyConfiguration` serializes normalized snake_case JSON as UTF-8 and uses `ProtectedData.Protect(..., DataProtectionScope.CurrentUser)`; decryption uses the same CurrentUser scope. Corrupt, invalid Base64, malformed, or incompatible payloads normalize safely to `none`.
- The real DPAPI round-trip and persisted-file privacy test passed, as did the focused `Proxy` suite covering blank/invalid fallback and UTF-8 payload shape.
- The engine stores proxy state only in process memory and its parser accepts only `none`, `http`, and `socks5`, rejects invalid ports/types/extra fields, strips host/username consistently, and preserves password whitespace.
- `PUT /runtime/proxy` is token-protected, returns an empty 204 on success, never echoes rejected or accepted data, and logs only boolean `proxy_configured`.
- Diagnostics adds only boolean `proxy_configured`; its exact key-set test passed and contains no host, port, username, password, URL, or submitted value.
- Accepted proxy updates clear every cached source client under the adapter lock. New client construction receives both current cookie and proxy state; HTTP and HTTPS both receive the same requests proxy mapping. The focused invalidation and boundary tests passed.
- The adapter percent-encodes credentials before creating the requests URL. `PySocks>=1.7,<2` is declared and its availability is tested for SOCKS5.
- A production-source scan found no proxy credential logging/status path; proxy material exists in memory, DPAPI output, request construction, or synthetic tests only.

## UI, accessibility, and behavior re-check

- `工具` → `代理设置` remains menu-only, semantically named, and has no shortcut.
- The dialog uses standard WinForms controls with associated labels and concise accessible names. Logical tab order is mode, host, port, username, password, save, clear, close; labels/panels are not tab stops. The password field retains `UseSystemPasswordChar`.
- `none` disables dependent fields while preserving readable text, and saving `none` sends the clear request before stale disabled values can be validated.
- Mode changes and close do not transfer or persist. Explicit save/clear is required, and outcomes use visible text plus a polite UIA notification with predictable focus.
- Startup and successful reconnect transfer persisted proxy silently through the non-announcing presenter path. There is no proxy-triggered engine restart.
- The success/clear message is exactly `代理设置将在重启应用后生效。`, and the focused exact-wording/configuration test passed.
- Failure text remains catalog-based and contains no proxy values; presenter busy state always ends.

## Compatibility, patch, and report

- The task diff contains only the intended Task 8 model, persistence, API, presenter, dialog/menu, engine runtime/adapter, dependency, tests, report, and cumulative-patch files. No Task 9 scope was found.
- Source diff checks against the parent and the amended cumulative range are clean.
- `task8.patch` is byte-for-byte identical to `git diff --no-ext-diff --binary 906ed65^ df59025 -- musicdl-accessible`, is 98,583 bytes, and reverse-applies cleanly.
- Its Git blob SHA-1 is `fdb04d13107f4b3843beb2112b0050a8492f8459`, matching the report. The raw Windows file SHA-1 is `ddc8fb3652867b9e32b6095df9e02d59245e2262`; this distinction is informational, not a defect.
- The report's focused/full totals, zero-warning Release build claim, reverse-patch claim, privacy matrix, restart wording, cache behavior, diagnostics key set, and remediation descriptions match fresh evidence.

## Fresh verification evidence

| Verification | Result |
|---|---|
| API `UpdateProxyAsync` focused tests | **3 passed**, 0 failed |
| Presentation `Proxy` focused tests | **32 passed**, 0 failed |
| Engine `test_proxy_runtime.py` | **9 passed**, 0 failed; 1 existing TestClient deprecation warning |
| Proxy busy-state/focus focused test | **1 passed**, 0 failed |
| Exact restart wording focused test | **1 passed**, 0 failed |
| Real DPAPI round-trip focused test | **1 passed**, 0 failed |
| Adversarial direct/presenter HTTP/SOCKS5 redaction matrix | **4/4 requests passed** |
| Engine full suite | **202 passed**, 0 failed; 1 existing warning |
| Release build (after repository restore refresh) | Success, 0 warnings, 0 errors |
| Desktop full suite (`--no-build`) | **247 passed** (Models 30, API 30, Presentation 187), 0 failed, 0 skipped |
| `git apply --reverse --check task8.patch` | Pass |
| Cumulative patch byte comparison | Exact match |

One environment note: the first no-restore build encountered stale local RID restore assets (`NETSDK1047`). A normal `dotnet restore` followed by the required no-restore build succeeded cleanly. This does not alter committed source and is not a Task 8 defect.
