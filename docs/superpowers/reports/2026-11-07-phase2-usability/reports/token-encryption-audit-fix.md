# Phase 2 token-encryption audit fix

## Status

Implemented DPAPI CurrentUser encryption for the desktop engine-access token. `AppSettings.Token` remains the in-memory value used by the existing startup, form, engine-process, and client paths; persistence now uses `AppSettings.EncryptedToken`.

## TDD evidence

- **RED:** Added `AppSettingsStoreTests` coverage with only `SYNTHETIC-ENGINE-TOKEN-7301`. The focused Release run failed 4 tests / passed 5 (9 total) because `EncryptedToken` was absent, plaintext `Token` was persisted, and missing/corrupt encrypted payloads regenerated a token instead of loading empty.
- **GREEN:** The same focused Release filter then passed 9/9 after token encryption and migration were implemented.

## Files

- `musicdl-accessible/desktop/src/Desktop.UI/Settings/AppSettingsStore.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/AppSettingsStoreTests.cs`

## Migration and fallback behavior

- A legacy plaintext `Token` is accepted on load so migration is non-destructive.
- The next save removes the serialized `Token` property and writes only `EncryptedToken`.
- Missing or corrupt `EncryptedToken` payloads load as an empty token, do not throw, and save safely without reintroducing plaintext.
- The encrypted payload uses the existing `ProtectedSettings` UTF-8 JSON + DPAPI CurrentUser pattern.

## Verification totals

- Focused settings/protected tests: **9 passed / 9 total**.
- Python engine suite (`engine\.venv\Scripts\python.exe -m pytest`): **202 passed / 202 total**, 1 third-party deprecation warning.
- Desktop Release build: **0 warnings / 0 errors**.
- Full desktop Release tests: **250 passed / 250 total** (`30 + 30 + 190`).

## Privacy evidence

- Tests use a synthetic token only.
- Round-trip and migration tests assert the persisted file has no `Token` property and does not contain the synthetic plaintext value.
- The implementation did not change API headers, logging, diagnostics, Cookie/proxy handling, UI focus, or UIA/accessibility masking.
