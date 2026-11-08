# Task 5 Report: Local Rolling Logs and Redaction

Date: 2026-11-08; review remediation: 2026-11-09
Branch: `release/final-audit`
Base commit: `ebf6444 feat: add accessible engine diagnostics`

## Status

Implemented through strict RED/GREEN cycles. The engine now writes UTC, UTF-8 rolling logs with central message/exception redaction, emits all nine required events, and exposes the log directory/file only through the existing authenticated diagnostics contract. The desktop diagnostics dialog adds an accessible folder-opening action with local-path and log-file relationship guards.

## RED Evidence

- New engine redaction/logging modules did not exist initially. From `musicdl-accessible/engine`:

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py tests/test_logging_setup.py -q
1 warning, 2 errors in 0.16s
```

  Both collections failed with `ModuleNotFoundError: No module named 'engine.redaction'` and `No module named 'engine.logging_setup'`.

- Diagnostics path additions failed before implementation:

```text
.\.venv\Scripts\python.exe -m pytest tests/test_diagnostics.py tests/test_diagnostics_api.py -q
2 failed, 8 passed, 1 warning in 0.39s
```

  The direct test failed on the missing `engine.logging_setup`; the API contract test reported two missing response fields.

- Desktop tests were added before production properties/action. An initial test-authoring syntax mistake produced 44 compiler errors and was corrected without production changes. The meaningful focused RED build then failed on the missing model properties, two-argument dialog constructor, and `OpenLogFolder` method:

```text
dotnet build WindowsCore.sln
0 warnings, 31 errors
```

- Additional privacy TDD regressions each failed for the expected missing redaction behavior before fixes:
  - multi-word token values remained in output (1 failed);
  - the second value in a Cookie JSON object remained in output (1 failed);
  - the second value in a Cookie JSON array remained in output (1 failed).
- UTC verification failed initially because `RedactingFormatter.converter` was still `time.localtime`, not `time.gmtime` (1 failed).
- Task 5 review remediation was added RED-first at `fc1ba08`. The focused run exposed all three review defects at once:

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py tests/test_search_job_cancellation.py -q
5 failed, 16 passed, 1 warning in 0.50s
```

  Token JSON, nested Authorization, proxy assignments/userinfo, and nested proxy payloads retained their secrets. The all-queued cancellation recorder initially captured no events because the new test logger was not set to INFO; after correcting only that harness setup, its focused run failed with search.job_finished before search.job_cancel_requested.

- Final re-review remediation was added RED-first against `bde2629`. Fresh adversarial tests for composite/repeated credentials, nested credential objects, deeply nested Cookie JSON, `Proxy-Authorization`, formatter emission, and preservation of following safe fields initially failed:

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py -q
9 failed, 12 passed, 1 warning in 0.14s
```

  The failures exposed orphaned credential tails, retained second secrets in arrays/objects, unchanged `Proxy-Authorization`, and removal of safe URLs/fields following credentials. The working implementation was then restored byte-for-byte and focused tests passed.

- Final I5 remediation was added RED-first against `717e9ed`. New direct-redaction and `RedactingFormatter` probes for both Cookie examples initially failed:

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py -q
2 failed, 21 passed, 1 warning in 0.15s
```

  Both probes emitted only `Cookie: REDACTED`. A first general-field boundary change then failed the existing standard-Cookie regression (`1 failed, 22 passed`) at `other=password-cookie`; the final boundary preserves semicolon-delimited Cookie pairs while stopping at a following safe URL/field.

A captured-event test harness initially replaced the logging handler's reusable lock with a non-reentrant lock and hung. Debugging with `faulthandler` identified the test harness lock as the cause; it was changed to a separate records lock before rerunning GREEN verification.

## GREEN Evidence

Focused engine suites:

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py tests/test_logging_setup.py tests/test_event_logging.py -q
32 passed, 1 warning in 0.27s
```

```text
.\.venv\Scripts\python.exe -m pytest tests/test_search_job_cancellation.py -q
8 passed, 1 warning
```

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py -q
23 passed, 1 warning in 0.02s
```

```text
.\.venv\Scripts\python.exe -m pytest tests/test_redaction.py tests/test_search_job_cancellation.py -q
31 passed, 1 warning in 0.10s
```

```text
.\.venv\Scripts\python.exe -m pytest tests/test_diagnostics.py tests/test_diagnostics_api.py -q
10 passed, 1 warning
```

Full engine verification:

```text
.\.venv\Scripts\python.exe -m compileall -q engine tests
exit code 0
```

```text
.\.venv\Scripts\python.exe -m pytest -q
182 passed, 1 warning in 5.57s
```

The warning is the repository's existing FastAPI/TestClient `StarletteDeprecationWarning`.

Focused desktop diagnostics tests:

```text
dotnet test WindowsCore.sln --no-build --filter "FullyQualifiedName~Diagnostics"
Desktop.Models.Tests: 2/2 passed
Desktop.ApiClient.Tests: 1/1 passed
Desktop.Presentation.Tests: 8/8 passed
Desktop focused total: 11/11 passed
```

Full desktop verification from `musicdl-accessible/desktop`:

```text
dotnet build WindowsCore.sln
0 warnings, 0 errors
```

```text
dotnet test WindowsCore.sln --no-build
Desktop.Models.Tests: 30/30 passed
Desktop.ApiClient.Tests: 25/25 passed
Desktop.Presentation.Tests: 133/133 passed
Desktop total: 188/188 passed; 0 failed; 0 skipped
```

Combined automated total: **370 passed, 0 failed, 0 skipped**.

`git diff --check -- musicdl-accessible/engine musicdl-accessible/desktop` exits successfully. Whole-tree `git diff --check` reports only the nested patch artifact's `+ ` representation of an embedded blank context line; engine/desktop source diff checking is clean.

## Implementation Notes

- `engine/engine/logging_setup.py`
  - defaults to `<engine-root>/.musicdl-runtime/logs/musicdl-accessible.log`;
  - installs `RotatingFileHandler(maxBytes=1048576, backupCount=5, encoding="utf-8")`;
  - formats UTC timestamps with `time.gmtime`;
  - redacts the fully formatted record, including traceback text;
  - provides one `log_event` helper for safe structured fields.
- `engine/engine/redaction.py`
  - redacts token/password assignments and their composite/repeated/nested values in plain text and JSON, URL query values, Cookie headers/bodies (including nested bodies), and complete Authorization/Proxy-Authorization headers/bodies;
  - redacts nested/malformed Authorization array and object representations as a whole, so embedded credentials cannot survive;
  - redacts proxy password userinfo in HTTP and SOCKS URLs while preserving the scheme, username, host, and port;
  - preserves URL query parameter names and writes `REDACTED` values;
  - preserves safe text/URLs/fields following token, password, Authorization, Proxy-Authorization, and Cookie values while ensuring no secret fragment or orphaned credential tail remains;
  - Cookie values use the general safe-field/URL boundary except immediately after `;`, so standard semicolon-delimited pairs and nested JSON bodies remain fully credential-redacted;
  - handles the tested malformed URLs, JSON/nested structures, empty/non-string input, and mixed-case credentials. This is not a claim of universal recognition of every possible arbitrary credential encoding.
- Required events:
  - `engine.started`
  - `engine.download_directory_fallback`
  - `search.job_created`
  - `search.job_cancel_requested`
  - `search.job_finished`
  - `download.task_created`
  - `download.task_finished`
  - `settings.updated`
  - `diagnostics.requested`
- Search/download events contain task/job IDs, counts, state, safe error codes, and byte counts only. Search keywords, song titles, song URLs, credentials, Cookies, and Authorization values are not emitted.
- `DiagnosticsInfo` preserves all 18 Task 4 fields and appends `log_directory` then `log_file_path`. No other API response shape changed.
- Task 2 cancellation state transitions remain unchanged. The request event is emitted under the manager lock before queued sources are terminalized, preserving manager→logger lock order and the causal request-before-finished sequence for immediate cancellation.
- Task 3 error normalization is unchanged. No raw technical exception text is logged.
- Task 4 diagnostics authentication/privacy tests continue to pass with planted token, Cookie, Authorization, proxy, and environment secrets.

## Privacy Matrix

| Input/log surface | Behavior | Evidence |
|---|---|---|
| Token assignment/JSON field | Key retained, plain and quoted values replaced with `REDACTED` | `test_redaction.py` |
| Token in URL query | Query parameter name retained, all query values replaced | `test_redaction.py` |
| Cookie header | Full value replaced, never logged | `test_redaction.py` |
| Cookie JSON object/array body | Every contained value replaced | `test_redaction.py` |
| Authorization header/body/nested representation | Complete labeled value replaced, never logged | `test_redaction.py` |
| Proxy password assignment and URL userinfo | Secret replaced; scheme, username, host, port, and non-secret JSON structure retained | `test_redaction.py` |
| Tested malformed URL/nested input | Defensive processing; tested credential text absent | `test_redaction.py` |
| Exceptions/tracebacks | Complete formatted record passes central redactor | `test_logging_setup.py` |
| Required lifecycle events | Only safe IDs/counts/state/action and configured safe paths | `test_event_logging.py` |
| Diagnostics response | Prior fields unchanged; only two safe log paths appended | `test_diagnostics*.py` |
| Desktop launcher | Real, existing, resolved local directory only; file relationship checked; no log file opened | `DiagnosticsFormTests.cs` |

The actual default engine log was inspected after the full suite. It contains structured event IDs, states, counts, and configured directory paths; search keywords, song URLs/titles, tokens, passwords, Cookies, and Authorization values were absent.

## Accessibility

- Added a standard WinForms `Button` with:
  - text and `AccessibleName` `打开日志文件夹`;
  - explicit click handler;
  - `TabIndex = 4`, after the existing text/copy/close order;
  - no shortcut or automatic activation.
- Existing accessible names, the explicitly associated read-only diagnostics text, and prior Tab indices are preserved.
- The action reports success/failure through visible text plus the existing UIA polite-notification path and does not move focus.
- Tests inject a folder-opening delegate, so no real Explorer window is launched. Guard tests reject URLs, UNC paths, missing directories, files, and a log path that is unrelated to the directory.
- Production opens only the resolved directory with `UseShellExecute`; it never passes the log file path to the shell.

## Files Changed

Production:

- `musicdl-accessible/engine/engine/logging_setup.py` (new)
- `musicdl-accessible/engine/engine/redaction.py` (new)
- `musicdl-accessible/engine/engine/app.py`
- `musicdl-accessible/engine/engine/search_jobs.py`
- `musicdl-accessible/engine/engine/tasks.py`
- `musicdl-accessible/engine/engine/diagnostics.py`
- `musicdl-accessible/desktop/src/Desktop.Models/DiagnosticsModels.cs`
- `musicdl-accessible/desktop/src/Desktop.UI/Forms/DiagnosticsForm.cs`

Tests:

- `musicdl-accessible/engine/tests/test_redaction.py` (new)
- `musicdl-accessible/engine/tests/test_logging_setup.py` (new)
- `musicdl-accessible/engine/tests/test_event_logging.py` (new)
- `musicdl-accessible/engine/tests/test_diagnostics.py`
- `musicdl-accessible/engine/tests/test_diagnostics_api.py`
- `musicdl-accessible/desktop/tests/Desktop.Models.Tests/DiagnosticsModelTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/DiagnosticsFormTests.cs`
- `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`

Artifacts:

- `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task5.patch`
- `docs/superpowers/reports/2026-11-07-phase2-usability/reports/task5.md`

## Patch and Self-Review

The cumulative Task 5 patch was regenerated from the Task 4 base commit through the amended Task 5 commit with:

```text
git diff --binary ebf644489da1e547f3e1794b81f719134c998b12..HEAD --output=docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task5.patch -- musicdl-accessible/engine musicdl-accessible/desktop
```

`git apply --stat` parses the complete patch successfully:

```text
18 files changed, 1572 insertions(+), 19 deletions(-)
```

The committed patch SHA-256 is `0059A7AA987535D1CBAAE4D67E7918DC09A9DDE511648C8596CC6FB88C7A9E06`; it is checked byte-for-byte against the post-amend engine/desktop source diff.

Self-review checks performed:

- exact rotating limits and UTF-8 encoding asserted;
- UTC converter asserted, not merely inferred from a `Z` suffix;
- rotation at the 1,048,576-byte boundary and five-backup cap asserted;
- concurrent emits assert all 200 unique records are present;
- all nine required events are covered, including default-directory fallback;
- redaction covers full formatted exceptions, JSON credential fields, nested Authorization, proxy password assignments/userinfo, not only event summaries;
- all-queued cancellation now records the request before terminal completion without changing cancellation state or lock ownership order;
- no production secret literal or credential field was added;
- diagnostics field order is exact and prior API contracts remain intact;
- folder launching is test-injected and guarded;
- no unrelated progress ledger or review artifacts are included.

## Concerns

- Manual NVDA/Narrator, keyboard-only, High Contrast, and DPI audits remain scheduled for the Phase 2 final accessibility audit.
- The only test warning is the pre-existing FastAPI/TestClient `StarletteDeprecationWarning`.
