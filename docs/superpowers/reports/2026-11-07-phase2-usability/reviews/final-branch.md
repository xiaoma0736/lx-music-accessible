# Final branch review: musicdl-accessible Phase 2

- **Date:** 2026-11-11
- **Branch:** `release/final-audit`
- **Range:** `83720ff..ee6fe6743e18d0d46669692e5b4904b75b951101`
- **HEAD:** `ee6fe6743e18d0d46669692e5b4904b75b951101`
- **Verdict:** **BRANCH NOT APPROVED FOR PHASE 2 COMPLETION** — two Important implementation defects remain. This is separate from the already recorded manual accessibility blockers and is **not a release certification**.

## Important findings

### I1. Download polling exceptions bypass normalization and can expose raw credential-bearing text

`musicdl-accessible/engine/engine/tasks.py` catches an exception from `handle.poll()` and directly assigns:

```text
download_start_failed
poll failed: {type(error).__name__}: {error}
```

`TaskManager._fail` places that value in `DownloadTask.error_message` and the download-failed event, and `MainForm.SetTasks` displays `task.ErrorMessage` directly. This bypasses `normalize_failure`, violates the Phase 2 rule that download failures route through the error catalog, and can violate the global prohibition on returning token/Cookie/credential text.

A read-only runtime probe injected a synthetic token and Cookie value into a throwing `handle.poll()`. The resulting task returned `download_start_failed` with both synthetic values still present in `error_message`, confirming that the path is reachable through the public task contract rather than only through malformed adapter failure text. Existing suites did not cover this exception branch.

**Required direction:** normalize this branch to a stable code and fixed Chinese message, with the technical detail sent only through redacted logging, and add a regression test that proves planted credential markers cannot reach `error_message`, events, or the UI.

### I2. A real completed-download failure uses English UI text instead of the required Chinese action text

When a download handle reports success but `_safe_completed_path` rejects the file, `tasks.py` assigns stable code `file_not_available` but the English message `Download reported success but file is unavailable.` The desktop queue renders that message directly. This violates the Phase 2 requirement that failures use stable codes with actionable Chinese display text.

**Required direction:** add or map this stable code to fixed Chinese action text at the engine/desktop boundary and cover the queue-facing rendering.

## Range and artifact review

- The range contains the eight planned implementation commits, the token-encryption fix `e1cc7ea`, and final audit docs commit `ee6fe67`.
- `e1cc7ea` is correctly scoped to token persistence, its tests, and its implementation report. It uses DPAPI CurrentUser-protected UTF-8 JSON, suppresses plaintext `Token` serialization, migrates legacy plaintext on save, and does not alter Cookie/proxy protection.
- `ee6fe67` contains documentation/review/evidence files only; no application code is included.
- The uncommitted progress-ledger change removes only a UTF-8 BOM from the title and is documentation-only.
- All eight task patch artifacts are byte-identical to fresh `git diff --binary <task-parent> <task> -- musicdl-accessible` ranges. This includes task 8's reported source patch.
- Reports and reviews consistently identify final Task 5 amendments and the final approved commit; the older non-approval entries remain as history rather than being hidden.
- Secret scans of final documentation and evidence additions found only clearly synthetic test values; the raw manual-evidence JSON contains only local paths, PIDs, counts, and status text.
- No public redistribution artifact was found.

## Hygiene checks

- `git diff --check 83720ff..ee6fe67` exits nonzero with 297 trailing-whitespace markers, all inside the eight nested patch snapshots. These are single-space blank patch-context lines required by valid unified diffs and by byte-identical artifact preservation.
- Excluding `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/*.patch`, the range check is clean.
- `git diff --check`, `git diff --cached --check`, and `git show --check ee6fe67` are clean for the current documentation-only tree and the final docs commit.

## Automated verification

| Command | Working directory | Result |
|---|---|---|
| `.venv\Scripts\python.exe -m pytest -q` | `musicdl-accessible/engine` | **PASS:** 202 passed, 0 failed, 1 pre-existing Starlette/httpx deprecation warning, in 8.19s |
| `dotnet build WindowsCore.sln -c Release` | `musicdl-accessible/desktop` | **PASS:** 0 warnings, 0 errors |
| `dotnet test WindowsCore.sln -c Release --no-build` | `musicdl-accessible/desktop` | **PASS:** 250/250 passed (Models 30, ApiClient 30, Presentation 190), 0 failed, 0 skipped |

Environment note: the first Release build attempt was blocked only by leftover audit app PID 15036 locking the shared Release output. After that specific process was closed, the exact required build and test commands completed successfully. This is not a source defect.

## Accessibility and release boundary

Code-level review found the intended explicit actions, stable Tab ordering, accessible names, focus/selection preservation, progress announcements, protected inputs, authenticated diagnostics/runtime endpoints, rolling redacted logs, localized source names, path-contained folder opening, and Cookie/proxy DPAPI persistence.

The documentation correctly keeps these blockers explicit at the top and in the addendum: human keyboard-only completion, physical `Ctrl+Shift+C` delivery, full NVDA, Narrator, High Contrast, and 100/125/150% DPI. It correctly says **PARTIAL PASS / NOT RELEASE CERTIFIED** and does not claim release or accessibility certification.

Because I1 and I2 remain, the branch cannot be approved even though all recorded automated suites pass and the manual blockers are honestly documented.

## Post-fix automated totals

The I1/I2 fix recorded in `reports/final-branch-fix.md` was verified after this review. The new final automated totals are **206 engine tests passed** (one pre-existing third-party deprecation warning), **0 desktop build warnings/errors**, and **252/252 desktop tests passed**. The historical table above remains the base-review evidence and is not altered.
