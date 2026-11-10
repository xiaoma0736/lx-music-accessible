# Task 7 Report — Encrypted source Cookie management

## Scope

Implemented exactly Task 7 for `release/final-audit`. No proxy configuration or other Task 8 behavior was added.

## Files

### Desktop production
- `musicdl-accessible/desktop/src/Desktop.UI/Desktop.UI.csproj`
- `musicdl-accessible/desktop/src/Desktop.UI/Settings/AppSettingsStore.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Security/ProtectedSettings.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Forms/SourceCookieForm.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`

### Engine production
- `musicdl-accessible/engine/engine/app.py`
- `musicdl-accessible/engine/engine/adapter.py`
- `musicdl-accessible/engine/engine/musicdl_adapter.py`

### Tests
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/ProtectedSettingsTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/SourceCookieFormTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainFormTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeEngineClient.cs`
- `musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- `musicdl-accessible/engine/tests/test_source_cookie_runtime.py`
- `musicdl-accessible/engine/tests/test_source_cookie_adapter.py`

## TDD / RED–GREEN evidence

- Engine route and adapter RED: the first run of the two new engine files produced **7 failed** because the route was 404 and `MusicDLAdapter.update_source_cookies` did not exist. GREEN: the same focused command later reported **7 passed**.
- DPAPI/settings RED: `ProtectedSettingsTests` first failed compilation because `Desktop.UI.Security` did not exist. GREEN: **4 passed**, including real Windows DPAPI CurrentUser round trip and malformed-payload fallback.
- API client RED: `UpdateSourceCookiesAsync` first failed compilation as missing. GREEN: contract and error-privacy tests pass.
- Presenter/UI RED: `SourceCookieForm` first failed compilation as missing and the fake client exposed the new interface member. GREEN: presenter and form suites pass.
- Startup/reconnect persistence RED: both new MainForm tests first reported empty request collections. GREEN: persisted encrypted values transfer on startup and reconnect without plaintext status leakage.
- Nonconforming-error RED: a client test first found the synthetic request value in the parsed exception message. GREEN: exact request values are redacted from client errors.

Focused final totals:
- Engine Cookie suites: **7 passed, 1 existing Starlette deprecation warning**.
- Desktop focused Cookie/API/persistence suites: **11 passed** plus **4 ProtectedSettings tests passed** (**15 total**).
- Combined Task 7 focused checks: **24 passed**.

## Behavior

- `AppSettings.EncryptedSourceCookies` stores Base64 DPAPI CurrentUser-protected UTF-8 JSON with stable source IDs as keys.
- `ProtectedSettings` supports injected protection delegates for deterministic tests. Invalid Base64, corrupt DPAPI payloads, invalid UTF-8/JSON, and protection failures return an empty dictionary instead of throwing into UI.
- Settings loading/normalizing does not decrypt; decryption occurs only when opening the Cookie dialog or transferring a persisted value after successful engine initialization.
- Empty Cookie input and `清除全部` both transfer an empty mapping and clear local encrypted state.
- Persisted Cookies are re-transferred after successful startup initialization and after a successful reconnect. Reconnection preserves the encrypted field when rewriting settings.
- `PUT /runtime/source-cookies` requires `X-Engine-Token`, accepts only the exact snake_case contract, rejects unknown or non-string values with fixed errors, stores values only in adapter/engine memory, and returns 204 with an empty body. A new app/adapter has no stored values, so engine restart clears runtime state.
- Updating Cookies invalidates affected cached clients. The next adapter client build receives the Cookie through `default_search_cookies`; the original three-argument no-cookie factory contract remains compatible.
- Diagnostics remains unchanged and continues exposing only the existing capability count `cookie_source_count`; no stored-value count or Cookie value was added.

## Privacy matrix

| Surface | Result | Evidence |
|---|---|---|
| Desktop settings | Plaintext never persisted; only `EncryptedSourceCookies` | DPAPI round-trip and persisted-file scan tests |
| DPAPI corruption | Safe empty dictionary, no UI exception | malformed payload tests |
| Engine API response | 204 empty body; auth/unknown/malformed errors do not echo values | route tests |
| Engine diagnostics | Capability count only; no stored values or new key | diagnostics contract test |
| Engine logs | Count-only structured event; no Cookie context/value | capturing logger test plus existing central redaction |
| Desktop API exceptions | Exact request value is redacted if a nonconforming server echoes it | API client error-privacy test |
| Presenter status/error | Fixed Chinese text only | presenter privacy tests |
| Cookie dialog/status | Fixed save/clear/failure messages only | form privacy tests |
| Reports/patch | No real Cookie value; only clearly synthetic test tokens in test additions | patch scan and review |

## Accessibility review

- Tools menu item is `Cookie 设置`, menu-only, has no shortcut, and is disabled while the view is busy.
- Dialog and input accessible names are stable; the form name is `Cookie 设置` and the input name is `QQ音乐 Cookie`.
- The label is associated with the input, uses no mnemonics, and is excluded from tab order.
- The input is multiline with system password mode and stable tab order. The accessible explanation states local-only storage, personal use, and that Cookies must not be shared.
- `保存 Cookie`, `清除全部`, and `关闭` are explicit button actions with stable tab order. There are no accept/cancel button shortcuts and no background-triggered actions.
- Initial focus is the input. Focus moves predictably to the activated save/clear button on success and remains actionable on failure; close does not transfer or persist.
- Status changes use a UIA notification with visible-label fallback. Standard WinForms controls, the system message font, DPI scaling, labels, and non-tab-stop containers are retained.
- Automated accessibility contract tests cover names, association, tab order, explicit activation, focus behavior, explanation, and menu shortcut state. Manual NVDA/Narrator/high-contrast/DPI review remains scheduled for Task 9.

## Commands and results

- `engine\.venv\Scripts\python.exe -m pytest`
  - **193 passed, 1 warning** (existing Starlette deprecation warning).
- `dotnet build WindowsCore.sln`
  - Build succeeded with **0 warnings, 0 errors**. A subsequent `--no-restore` build also succeeded after package restoration.
- `dotnet test WindowsCore.sln --no-build`
  - **Desktop.Models.Tests: 30 passed**
  - **Desktop.ApiClient.Tests: 27 passed**
  - **Desktop.Presentation.Tests: 155 passed**
  - Total: **212 passed, 0 failed**.
- Focused commands listed in the RED/GREEN section finished with **24 Task 7 tests passed**.
- `git diff --check 0521a15 -- musicdl-accessible/engine musicdl-accessible/desktop`
  - Passed (line-ending advisories only, no whitespace errors).

## Patch

Cumulative engine+desktop patch from `0521a15` through the working tree:

- `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task7.patch`
- Current patch size: 76,822 bytes.
- Patch summary: 19 files, 1,524 insertions, 20 deletions.
- Patch scan found synthetic test tokens only in test additions; no real or user-provided Cookie value is present.

## Self-review

- [x] DPAPI CurrentUser protection and injectable delegates.
- [x] Safe malformed/corrupt fallback.
- [x] Encrypted-only desktop persistence.
- [x] Startup and reconnect transfer of persisted encrypted Cookie state.
- [x] Authenticated snake_case engine route with fixed errors and no echo.
- [x] Engine-memory-only runtime state.
- [x] Cache invalidation and subsequent search use through the adapter boundary.
- [x] Existing diagnostics contract preserved.
- [x] Accessible dialog, menu-only command, explicit activation, and predictable focus.
- [x] Full engine and desktop verification pass.
- [x] No proxy/Task 8 behavior included.
- [x] Unrelated progress ledger/review files remain uncommitted.

Concerns: none blocking. The only test warning is pre-existing Starlette/httpx deprecation, and manual assistive-technology checks are intentionally deferred to Task 9 per the phase plan.
