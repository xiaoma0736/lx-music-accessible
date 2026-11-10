## Independent final re-review (amended commit 717e9ed)

Reviewed commit: `717e9ed3063b593a9660a1a4992dd792fb791ff5`
Date: 2026-11-09
Branch: `release/final-audit`

### Verdict

**SPEC NOT APPROVED / QUALITY NOT APPROVED.** I1, I2, M2, I3, and I4 are closed, but a fresh required structure-preservation probe found one new Important defect.

### New finding

- **I5 — Safe text following a Cookie credential is discarded.** `_cookie_value_end` recognizes only another credential label as a boundary, not a safe URL or ordinary field. Fresh direct results:
  - `Cookie: session=final-cookie-secret safe=keep` → `Cookie: REDACTED`;
  - `Cookie: session=final-cookie-secret https://safe.invalid/a safe=keep` → `Cookie: REDACTED`.
  A fresh `RedactingFormatter.format` probe likewise emitted `Cookie: REDACTED` and omitted `safe=keep`. This violates the explicit requirement that safe text following credentials be retained and makes the report's blanket “safe text/URLs/fields following a credential value” claim inaccurate.

### Prior findings and required probes

- I1/I2 no longer leak: JSON tokens, nested Authorization, password assignments, and HTTP/SOCKS userinfo secrets were replaced while schemes, usernames, hosts, ports, and safe URL structure remained.
- I3 no longer leaks: credential arrays, comma lists, repeated assignments, nested JSON credential objects, deeply nested Cookie bodies, Authorization, and Proxy-Authorization all omitted every planted fragment and produced no orphaned tails.
- I4 is fixed for token/password/Proxy-Authorization and valid JSON: following safe URLs/fields remained and JSON parsed with non-secret structure retained.
- `RedactingFormatter` omitted all planted token, password, Cookie, Authorization, and Proxy-Authorization values.
- The immediate-cancellation ordering test passed (`1 passed, 1 warning`) with `search.job_cancel_requested` before terminal `search.job_finished` and no deadlock.

### Fresh verification

From `musicdl-accessible/engine`, using `engine\.venv\Scripts\python.exe`:

```text
python -m compileall -q engine tests
exit code 0

python -m pytest -q
180 passed, 1 warning in 5.91s
```

From `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln
0 warnings, 0 errors

dotnet test WindowsCore.sln --no-build
Desktop.Models.Tests: 30/30 passed
Desktop.ApiClient.Tests: 25/25 passed
Desktop.Presentation.Tests: 133/133 passed
Total: 188/188 passed; 0 failed; 0 skipped
```

Combined automated total: **368 passed, 0 failed, 0 skipped**.

The report's RED/GREEN totals and patch statistics match the commit. The committed Task 5 patch is byte-identical to a fresh `git diff --binary ebf6444..717e9ed -- musicdl-accessible/engine musicdl-accessible/desktop`; both SHA-256 hashes are `1E51909BC956D3BEBF9DDCFF96EA06082948C6762ED3311B0CDFE1FAA734CFBB`. `git apply --stat` reports 18 files, 1,522 insertions, 19 deletions; reverse-apply check and source diff check pass.

No application code was modified and no commit was made during this final re-review.

---## Final re-review (latest)

Reviewed amended commit: `bde26295f1c8deba189c14e4789d4c9b0572b53c`
Date: 2026-11-09
Branch: `release/final-audit`

### Verdict

**SPEC NOT APPROVED / QUALITY NOT APPROVED.** The original I1 JSON-token/nested-Authorization leaks, I2 proxy password/userinfo leaks, and M2 immediate-cancellation ordering are fixed, and all automated suites pass. Fresh adversarial probes nevertheless found two new Important defects in the central redaction boundary and its diagnostic usefulness.

### New findings

- **I3 — Composite and additional standard credential representations still leak.** `_CREDENTIAL_ASSIGNMENT` consumes only the first scalar/segment of a composite value, `_COOKIE` supports only flat object/array bodies, and `_AUTHORIZATION_KEY` excludes `Proxy-Authorization`. Fresh `redact_text` results:
  - `token=["one-token-secret","two-token-secret"]` → `token=REDACTED,"two-token-secret"]`;
  - `password=["one-password-secret","two-password-secret"]` → `password=REDACTED,"two-password-secret"]`;
  - `{"password":{"one":"one-password-secret","two":"two-password-secret"}}` retains the second password;
  - `{"Cookie":{"session":"one-cookie-secret","metadata":{"value":"two-cookie-secret"}}}` retains the nested Cookie value;
  - `Proxy-Authorization: Bearer proxy-auth-secret` is unchanged, and a fresh `RedactingFormatter`/rotating-handler probe wrote that value to the log.
  This violates the global rule that token, Cookie values, Authorization headers, credential query strings, and proxy passwords must never be logged. As with the original I1/I2, current lifecycle events do not deliberately pass these payloads, but `redaction.py` is the advertised central defense for arbitrary messages and complete formatted exceptions.
- **I4 — Multi-word credential matching over-redacts and destroys useful non-secret structure.** For example, `password=proxy-password https://example.invalid:8080/path safe=keep` becomes exactly `password=REDACTED`; the safe URL and field disappear. A formatter probe likewise retained the first redacted URL but removed a following unrelated safe URL after `token=secret …`. Composite token/password replacements also leave malformed JSON tails. This fails the explicit requirement that non-secret structure remain useful and that redaction not over-redact, and makes the report's “non-secret JSON structure retained” claim inaccurate.

### Prior-finding verification

- The exact prior I1 probes now retain field names while replacing JSON token and nested Authorization values with `REDACTED`.
- The exact prior I2 probes now redact password assignments and HTTP/SOCKS URL userinfo while preserving username, scheme, host, and port.
- A fresh all-queued cancellation probe using the real rotating formatter produced `search.job_created`, `search.job_cancel_requested`, `search.job_finished`, returned final state `cancelled`, omitted the private keyword, and completed without deadlock. Focused cancellation/redaction tests and the full suites found no ordering regression.

### Fresh verification

From `musicdl-accessible/engine`, using `engine\.venv\Scripts\python.exe`:

```text
python -m pytest tests/test_redaction.py tests/test_search_job_cancellation.py -q
21 passed, 1 warning in 0.10s

python -m compileall -q engine tests
exit code 0

python -m pytest -q
172 passed, 1 warning in 5.57s
```

From `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln
0 warnings, 0 errors

dotnet test WindowsCore.sln --no-build
Desktop.Models.Tests: 30/30 passed
Desktop.ApiClient.Tests: 25/25 passed
Desktop.Presentation.Tests: 133/133 passed
Total: 188/188 passed; 0 failed; 0 skipped
```

Combined automated total: **360 passed, 0 failed, 0 skipped**.

The committed patch is byte-identical to a fresh `git diff --binary ebf6444..bde2629 -- musicdl-accessible/engine musicdl-accessible/desktop` (SHA-256 `C9995C2C414DAB1D6D7686AFB68BFB47B73077BE04DA645E50E1B1C26EAB7848`), reverse-applies cleanly, and reports the documented 18 files / 1,138 insertions / 19 deletions. The default production log after the full engine suite contained all nine required events, no known planted secret, no credential-key hit, and no generic URL. The report's numeric test/build and patch claims are accurate, but its privacy matrix overstates Cookie/composite credential and structure-preservation coverage because of I3/I4.

No application code was modified and no commit was made during this re-review.

---
# Independent Task 5 Review

Reviewed commit: `fc1ba08cf887f443b2ceec280fb3a2ad454ad9c0`
Base commit: `ebf644489da1e547f3e1794b81f719134c998b12`
Branch: `release/final-audit`

## Verdict

**SPEC NOT APPROVED / QUALITY NOT APPROVED.**

The rolling-log wiring, diagnostics contract, desktop folder action, compatibility, patch artifact, and automated regression suites are strong. Two Important credential-redaction gaps remain in the central privacy boundary, however, so Task 5 cannot be approved under the explicit redaction and global privacy constraints. No Critical finding was found, and no Task 6 scope creep was found.

## Findings

### Critical

None.

### Important

- **I1 — Token-bearing JSON and malformed/nested Authorization payloads can pass through `redact_text`.** The redactor handles plain assignments, URL queries, Cookie bodies, and simple Authorization JSON, but not all message representations. Fresh probes produced:
  - `redact_text('{"token":"json-token-secret"}')` → `{"token":"json-token-secret"}` (secret unchanged);
  - `redact_text('{"X-Engine-Token":"json-token-secret"}')` → unchanged;
  - `redact_text('Authorization=[{"scheme":"Bearer","parameter":"authorization-secret"}]')` → `Authorization=REDACTED,"parameter":"authorization-secret"}]` (Authorization credential remains).
  This violates Task 5's “remove token values from message” requirement and the global prohibition on logging token/Authorization-bearing payloads. The currently wired lifecycle events do not pass request headers or bodies, and the actual generated log was clean, so this is Important rather than Critical; nevertheless `redaction.py` is explicitly the central defense for arbitrary/malformed messages and full formatted exceptions. The implementation report's blanket malformed-input and credential-safety claims are consequently overstated.
- **I2 — Proxy passwords are not redacted.** The Phase 2 global constraint says proxy passwords must never be logged. Fresh probes showed `password=proxy-password`, `proxy_password=proxy-password`, and `http://proxy-user:proxy-password@example.invalid:8080` all pass through `redact_text` unchanged. Tasks 7–8 have not introduced proxy state yet, but this Task 5 central redactor is the boundary that later logging must pass through and already advertises arbitrary-input safety. URL query values alone do not cover URL userinfo or password assignments.

### Minor

- **M1 — Design and Task 5 event lists disagree.** The implementation and tests emit the nine events exactly listed by Task 5: `engine.started`, `engine.download_directory_fallback`, the three search-job events, the two download-task events, `settings.updated`, and `diagnostics.requested`. The design section also lists `engine.stopped` and `download.directory_fallback`, which are absent with no lifecycle hook or corresponding test. Because the sequenced Task 5 contract narrowed the list to nine, this is treated as a specification/report reconciliation issue rather than a Task 5 implementation defect. It should be resolved before the final audit.
- **M2 — Immediate cancellation can record terminal completion before the cancellation request.** `_mark_source_cancelled` calls `_log_job_finished` while `cancel()` holds the manager lock, while `search.job_cancel_requested` is emitted after releasing the lock. For an all-queued/immediately terminal job, the actual generated log order was `search.job_created`, `search.job_finished state=cancelled`, then `search.job_cancel_requested state=cancelled`. Both required transitions are emitted, but this ordering can misrepresent causality in an audit log. Logging the request before terminalization, or buffering transition order under one consistent locking discipline, would be clearer.

### Advisory

- **A1 — Folder activation is tested through the internal method.** Tests verify button text, accessible name, tab order, handler wiring, path guards, and delegate-received directory, but call `OpenLogFolder()` directly rather than exercising Space/Enter on a visible dialog. This is a reasonable WinForms test limitation; standard `Button` semantics and `Click` wiring are present. Task 9 should cover real keyboard activation.
- **A2 — The nested patch artifact contains blank-context whitespace markers.** Engine/desktop source diff checking is clean. The patch parses, reverse-applies to the audited tree, and is byte-for-byte identical to the documented regenerated diff, so this is artifact-only.

## Requirements review

- `logging_setup.py` derives the safe engine-local default as `<engine-root>/.musicdl-runtime/logs/musicdl-accessible.log`, outside user download/search directories. It installs one `RotatingFileHandler` with `maxBytes=1048576`, `backupCount=5`, and UTF-8 encoding. Formatter conversion is `time.gmtime`, timestamps end in `Z`, the complete formatted record is redacted, concurrent emission is locked by the handler, and exact-boundary rotation is tested.
- The production wiring covers all nine Task 5 events. Search creation, cancellation request, terminal search completion, download creation, terminal download completion (including cancellation/failure), default-directory fallback, settings update, diagnostics request, and engine startup occur at their relevant transitions. Events use generated IDs, counts, states, safe error codes, byte counts, actions, and allowed paths rather than keywords, titles, URLs, headers, or request bodies.
- The actual default log was inspected after the fresh full engine suite. The suite appended lines 312–415; all required event names were represented. Planted values `test-token`, `authorization-secret`, `cookie-secret`, search keywords, `Fake Song`, `https://example.invalid/fake.mp3`, and redaction-test secrets were absent. There were zero generic URL, traceback, raw exception, or keyword hits. This verifies the actual wired event surface, although it does not cure I1/I2 in the general redactor.
- `log_event` redacts string context/message before calling the logger, and `RedactingFormatter` redacts the entire rendered record again, including traceback text. Search and download failure paths log normalized error codes, not raw exception messages. No request-header middleware or full-header event was added.
- URL query redaction preserves every parameter name and replaces every value with `REDACTED`, including repeated, empty, mixed-case, and malformed-query cases. Plain token assignments, full Cookie headers/bodies, and simple Authorization representations are covered by tests. See I1/I2 for credential representations that remain unsafe.
- `DiagnosticsInfo` preserves the prior 18 fields exactly and appends only `log_directory` then `log_file_path`, yielding exactly 20 ordered snake_case fields. `GET /diagnostics` remains token-protected. The desktop model deserializes/serializes the same 20-field contract and adds only the two corresponding normalized text lines; no credential or raw environment field was introduced.
- The diagnostics dialog uses a standard WinForms `Button` named/text `打开日志文件夹`, explicit `Click` only, `TabIndex=4`, and no timer/focus/background activation. Existing label association, read-only TextBox, copy/close behavior, names, tab order, visible status text, and UIA polite notification are preserved.
- Folder opening requires both absolute paths, a non-UNC fixed-drive root, canonical directory/file relationship, exact `musicdl-accessible.log` filename, and an existing directory. URL, UNC, file-as-directory, missing-directory, and mismatched-file cases are rejected. The shell receives only the resolved directory, never the file path. No focus movement is performed in the action/status path.
- API changes are additive and backward-compatible for existing clients. No `IEngineClient`/`EngineClient` production signature changed. Full suites cover Task 2 cancellation/progress/focus/selection, Task 3 normalized errors, and Task 4 diagnostics privacy without regressions.
- Fresh environment checks confirmed Python 3.13.12, FastAPI 0.162.0, and Pydantic 2.14.2. The desktop build uses the repository-wide C# 7.3 and net48 settings with standard WinForms controls.
- Scope is confined to Task 5 implementation/tests/report/patch. No Chinese source-name change, download-file management, Cookie/proxy runtime, redistribution artifact, or unrelated application code was added.

## Patch and report verification

- `git diff --check fc1ba08^ fc1ba08 -- musicdl-accessible/engine musicdl-accessible/desktop`: clean.
- `git apply --stat task5.patch`: 17 files changed, 940 insertions, 19 deletions.
- `git apply --check --reverse task5.patch`: clean.
- The documented regenerated engine/desktop diff and committed patch have the same SHA-256 (`9B1E279F4E5A987B0413386B6D32EF96D5950CA721AAB6A2A7B53333C1B559F6`).
- The report's fresh test/build totals and patch statistics match. Its “nine required events” statement matches Task 5 but not the design list (M1), and its malformed-input/central-redaction claims are too broad given I1/I2.

## Fresh verification

From `musicdl-accessible/engine`, using `engine\.venv\Scripts\python.exe`:

```text
python -m pytest -q
167 passed, 1 warning in 5.33s
```

The sole warning is the pre-existing FastAPI/TestClient Starlette deprecation.

From `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln
0 warnings, 0 errors

dotnet test WindowsCore.sln --no-build
Desktop.Models.Tests:     30/30 passed
Desktop.ApiClient.Tests:  25/25 passed
Desktop.Presentation.Tests: 133/133 passed
Total: 188/188 passed; 0 failed; 0 skipped
```

Combined automated total: **355 passed, 0 failed, 0 skipped**.

No application code was modified and no commit was made during this review.

---

## Independent final re-review (amended commit 3b43808)

Reviewed commit: `3b4380870e15d254705a623bb59cae9617112280`
Date: 2026-11-09
Branch: `release/final-audit`

### Verdict

**SPEC APPROVED / QUALITY APPROVED.** I5 is closed and no Critical or Important issue remains.

### Findings and probes

- The Cookie boundary now stops at a following safe URL/ordinary field while retaining semicolon-delimited Cookie content long enough to redact the complete header value.
- Direct and `RedactingFormatter` probes retained `safe=keep` and `https://safe.invalid/a safe=keep` after `Cookie: session=final-cookie-secret`.
- A semicolon-delimited multi-value Cookie redacted all three planted values; nested Cookie JSON redacted scalar, nested-object, and array credential values while preserving the safe JSON structure.
- Fresh token/password, Authorization, Proxy-Authorization, and URL-userinfo probes found no regressions in direct and formatter paths.
- Inspection covered `redaction.py`, `test_redaction.py`, the report, and cumulative patch; `git diff --check` and reverse patch application were clean.

### Fresh verification

- Engine compile: `python -m compileall -q engine tests`, exit 0.
- Focused engine: 31 passed, 1 warning.
- Full engine: 182 passed, 1 warning.
- Desktop build: 0 warnings, 0 errors.
- Desktop tests: 188 passed, 0 failed, 0 skipped (30 + 25 + 133).
- Combined automated total: 370 passed, 0 failed, 0 skipped.
- `git apply --stat`: 18 files changed, 1,572 insertions, 19 deletions.
- The committed patch and fresh `git diff --binary ebf6444..3b43808 -- musicdl-accessible/engine musicdl-accessible/desktop` are byte-identical; both SHA-256 hashes are `0059A7AA987535D1CBAAE4D67E7918DC09A9DDE511648C8596CC6FB88C7A9E06`.

No application code was modified and no commit was made during this re-review.
