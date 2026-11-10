# Independent Task 7 Review

Reviewed commit: `9f33a84d8700a0838459612975bc8e497411ca00`
Base commit: `0521a15e6b69daf66383e843b3ba6fb4086af5a2`
Branch: `release/final-audit`
Date: 2026-11-10

## Verdict

**SPEC APPROVED / QUALITY APPROVED.**

No Critical or Important finding remains. Task 7 implements the required encrypted source-Cookie workflow, preserves the prior task behavior and privacy boundaries, and passes fresh full engine, desktop build, and desktop test verification. The Minor and Advisory findings below do not block approval.

## Findings

### Critical

None.

### Important

None.

### Minor

- **M1 — The report’s focused desktop subtotal is worded inaccurately.** The report says the “Desktop focused Cookie/API/persistence suites” produced 11 plus 4 tests, or 15 total, but the two new API-client tests are not part of that 15; they are counted only in the later combined total. The actual Task 7 addition is 17 desktop tests plus 7 engine tests, or 24 focused checks, and the report’s final combined count of 24 is correct. This is a presentation/accounting ambiguity, not a missing or failing verification.

### Advisory

- **A1 — Historical RED evidence is not independently replayable.** Tests and implementation were committed together, so the report’s initial compilation/route failures cannot be reconstructed solely from repository history. The current tests are substantive, and all current-state implementation, privacy, accessibility, patch, build, and suite claims were independently verified.
- **A2 — Nonconforming-error redaction is exact-value based.** `EngineClient` redacts an exact request value from a raw error body before parsing. This covers the tested malicious echo and the conforming engine never echoes values, but a hypothetical endpoint that encodes or transforms an echoed value could evade exact-substring replacement. No leak was demonstrated for a valid Cookie/exact echo, so this is hardening advice rather than a Task 7 defect.

## Task and security review

### Desktop persistence

- `AppSettings` adds only `EncryptedSourceCookies`; loading and normalization never decrypt it and convert a null value to an empty string.
- `ProtectedSettings.Protect` serializes an ordinal-keyed dictionary as invariant UTF-8 JSON and returns Base64 from `ProtectedData.Protect(..., null, DataProtectionScope.CurrentUser)`.
- `Unprotect` accepts Base64 DPAPI bytes only through the CurrentUser delegate, decodes UTF-8 JSON into string values, and returns an empty dictionary for empty input, invalid Base64, corrupt or cross-user DPAPI payloads, invalid JSON, and delegate failures. Production tests exercise a real Windows CurrentUser round trip as well as malformed/corrupt fallback.
- A persisted-file test checks that settings contain `EncryptedSourceCookies`, do not contain the plaintext synthetic value, reload unchanged, and can still be decrypted under the same user.
- `SourceCookieForm` transfers only after explicit `保存 Cookie` or `清除全部` activation. It protects and persists only after transfer succeeds, reverts the in-memory encrypted field if settings saving fails, maps blank input to an empty mapping, and clears local state for `清除全部`.
- Startup and successful reconnect decrypt the existing payload and resend only a nonempty mapping without announcing it. Reconnect rewrites settings while preserving the encrypted field. Engine restart creates a new adapter and therefore has no previous runtime Cookie state.

### Engine runtime, API, and cache behavior

- `PUT /runtime/source-cookies` is behind the existing `X-Engine-Token` dependency. Authorization, malformed JSON/body shape, unsupported source, and non-string value failures return fixed error text; unsupported-source details list stable supported IDs only and never the submitted value.
- The route accepts exactly `{"cookies": {...}}`, validates keys against enabled `requires_cookie` source metadata, replaces the adapter mapping, emits only a count-bearing lifecycle event, and returns HTTP 204 with an empty body. It does not add a read-back endpoint.
- The production adapter stores `_source_cookies` only in process memory. Updating it invalidates only the union of previously and newly affected sources under the client lock; unaffected source clients remain cached.
- Subsequent `_client_for` calls construct a new client and pass the Cookie through `default_search_cookies`. Tests prove both adding and clearing invalidate the QQ Music client. A fresh local probe against the locked musicdl 2.14.0 client also confirmed that the accepted Cookie string reaches the actual QQ Music client’s cookie mapping.
- `DEFAULT_SOURCE_IDS`, display-name mapping, source APIs, blocking search, search jobs, and download behavior are unchanged from the parent. `QQMusicClient` remains the only Cookie-capable source, and no proxy persistence, runtime endpoint, UI, validation, or Task 8 scope was added.

### Privacy and redaction

- No Cookie value is placed in engine task events, task state, source results, search-job status, settings normalization, diagnostics, lifecycle context, or API response models.
- Diagnostics still reports only the existing capability count `cookie_source_count`; it does not report stored values or a configured-state count.
- `runtime.source_cookies_updated` logs only component/action/`cookie_source_count`; the capturing-logger test checks both rendered text and the record attributes.
- Search failures continue through `normalize_failure`, which maps raw upstream text to fixed catalog messages and does not interpolate exception text. `MainPresenter.DescribeError` likewise maps API, transport, and unknown exceptions to fixed catalog text.
- `SourceCookieForm`, presenter success/failure status, main status after dialog close, and API-client exceptions cannot expose the exact submitted value. The client’s nonconforming-server test proves an exact echoed request value is replaced before becoming an `EngineApiException`.
- `StartupForm` output was reviewed for the interaction: startup has no decrypted Cookie before successful initialization, and the new transfer path uses the safe presenter/catalog boundary rather than startup exception text.

### Artifact and patch privacy scan

- A non-patch repository scan found synthetic Cookie literals only in the new test sources; all are clearly labeled synthetic and non-secret.
- Parsing the patch showed those literals only in added desktop/engine test files, never production or report additions.
- The real Roaming settings file, LocalAppData application/build directory, and engine `.musicdl-runtime` tree contained zero synthetic Cookie hits after the suites and the local musicdl-client probe.
- Test settings use isolated temporary roots and delete them. The actual musicdl-client probe used `TemporaryDirectory`, and its redirected runtime logs also had zero synthetic Cookie hits.

## Accessibility and UI quality review

- The Tools menu contains exactly `Cookie 设置`; it has `AccessibleName = Cookie 设置`, `ShortcutKeys = Keys.None`, and is disabled with the other protected actions while the view is busy. This remains menu-only as required.
- The dialog and QQ Music input have stable concise accessible names. The label is associated through the project’s explicit `AccessibleLabel.AssociatedControl` contract, has no mnemonic, and is outside the tab chain.
- The input is a standard multiline WinForms TextBox with `UseSystemPasswordChar = true` and a vertical scrollbar. A fresh WinForms `CreateParams` probe confirmed `ES_PASSWORD` is present with multiline enabled, so the requested visual masking is real rather than only a property assertion.
- The local-only/personal-use/non-sharing explanation is visible, accessible, and outside the tab chain. Save/clear/close are the only tabbable actions after the input and have stable Tab indices 3–5.
- Save, clear, and close are explicit button actions. There is no accept/cancel button, so Enter merely edits the multiline input and Escape does not activate save/close. Focus starts on the input, remains on the input after failure, and predictably remains on the activated button after successful save/clear. Closing and mere focus/selection changes do not transfer or persist.
- The form uses standard controls, the system message font, DPI auto-scaling, non-focusable layout/labels/status, and visible status text. Status changes also request a UIA polite notification and fall back to refreshing the visible label.
- Existing polling updates preserve selected rows and do not call focus/select/ensure-visible from background paths. Full tests cover prior Task 2 generation/cancellation races, Task 3 fixed error catalog behavior, Task 5 redaction/rotation, and Task 6 disk-space/path/open-folder safeguards.
- Manual NVDA/Narrator/high-contrast/DPI review is explicitly deferred to Task 9; no claim of final manual certification is made by this commit.

## Compatibility and report accuracy

- Repository-wide desktop settings remain `LangVersion=7.3`, `TargetFramework=net48`, nullable and implicit usings disabled. The new C# compiles and tests execute on .NET Framework 4.8.
- The fresh engine environment is Python 3.13.12, FastAPI 0.162.0, and Pydantic 2.14.2. The manual `Request` route avoids model incompatibility while preserving the exact snake_case JSON contract.
- The implementation, scope, accessibility contract, privacy matrix, build/test totals, patch size/summary, and current-state TDD results in `reports/task7.md` match fresh evidence, except the focused-test subtotal wording in M1.
- No application code, tests, report, or patch were modified during this review; this review adds only `reviews/task7.md`.

## Patch verification

- `git diff --check 0521a15..9f33a84 -- musicdl-accessible/engine musicdl-accessible/desktop`: clean.
- `git apply --stat .../diffs/task7.patch`: 19 files changed, 1,524 insertions, 20 deletions.
- `git apply --check --reverse .../diffs/task7.patch`: clean.
- A fresh binary source diff of the same commit range is byte-identical to the committed patch.
- Patch SHA-256: `2ba4649fd29a13a901fe6a5c318dd7d5249805f6521737c81cfe21981c0e985f`.
- Patch size: 76,822 bytes.

## Fresh verification

From `musicdl-accessible/engine`, using `engine\.venv\Scripts\python.exe`:

```text
python -m pytest -q
193 passed, 1 warning in 5.77s
```

The warning is the existing FastAPI TestClient/Starlette deprecation.

From `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln -c Debug
0 warnings, 0 errors

dotnet test WindowsCore.sln -c Debug --no-build
Desktop.Models.Tests:        30/30 passed
Desktop.ApiClient.Tests:     27/27 passed
Desktop.Presentation.Tests: 155/155 passed
Total: 212/212 passed; 0 failed; 0 skipped
```

Combined automated total: **405 passed, 0 failed, 0 skipped**. The Task 7 diff adds 24 focused tests (7 engine and 17 desktop), all covered by the full runs above.

No application code was modified and no commit was made during this review.
