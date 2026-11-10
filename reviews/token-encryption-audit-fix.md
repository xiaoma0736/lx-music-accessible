# Independent review: token-encryption final-audit fix

**Commit:** `e1cc7eab2ec7cccfbf24d109a9cbd7024ff9b94a` (`fix(windows): encrypt engine token settings`)
**Branch:** `release/final-audit`
**Result:** SPEC APPROVED — QUALITY APPROVED

## Findings

- Critical: 0
- Important: 0
- Minor: 0

## Security review

- `AppSettingsStore` serializes `Token` as suppressed and persists only `EncryptedToken`; round-trip and migration tests additionally assert that the persisted JSON has no top-level `Token` property and contains no synthetic plaintext token.
- Token protection reuses `ProtectedSettings`: JSON is encoded as UTF-8, then protected with Windows DPAPI `DataProtectionScope.CurrentUser`. An independent runtime check decrypted a newly generated payload with CurrentUser DPAPI and decoded the expected UTF-8 JSON `{"value":"SYNTHETIC-ENGINE-TOKEN-7301"}`.
- A legacy plaintext token remains the in-memory token on load and is encrypted once on the next save. Saving removes plaintext `Token` and writes `EncryptedToken`.
- Missing, wrong-key, or corrupt encrypted token payloads resolve to an empty token without throwing; a subsequent save does not reintroduce plaintext.
- First-run settings with no settings file still generate a random 256-bit token. Token generation continues to use `RandomNumberGenerator`.
- Added tests and the implementation report contain only synthetic/placeholder values; no real secret was found.
- The implementation is limited to settings persistence and its tests/report. The existing in-memory token flow, `X-Engine-Token` API header behavior, engine-process environment behavior, token redaction, diagnostics, and logging production paths are unchanged.
- `EncryptedSourceCookies`, cookie update behavior, `EncryptedProxyConfiguration`, and proxy update behavior are preserved. The shared `ProtectedSettings` production implementation is unchanged by this commit.
- The source remains compatible with the repository's C# 7.3 and `net48` settings; the Release build completed with zero warnings and zero errors.

## Verification evidence

All commands were run independently on the audited working tree at this commit.

1. Focused settings/protected tests:
   `dotnet test .\WindowsCore.sln -c Release --filter "FullyQualifiedName~AppSettingsStoreTests|FullyQualifiedName~ProtectedSettingsTests"`
   **9 passed / 9 total; 0 failed.**
2. Full engine suite from `musicdl-accessible\engine`:
   `D:\000\codex\musicdl-accessible\engine\.venv\Scripts\python.exe -m pytest`
   **202 passed / 202 total; 0 failed; 1 third-party deprecation warning.**
3. Desktop Release build:
   `dotnet build .\WindowsCore.sln -c Release --no-restore`
   **Passed: 0 warnings, 0 errors.**
4. Full desktop Release tests:
   `dotnet test .\WindowsCore.sln -c Release --no-build`
   **250 passed / 250 total; 0 failed** (`30 + 30 + 190`).

No application code was modified during this independent review.
