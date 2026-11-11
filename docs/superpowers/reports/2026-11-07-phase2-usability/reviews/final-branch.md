# Final branch review: musicdl-accessible Phase 2

- **Date:** 2026-11-11
- **Branch:** `release/final-audit`
- **Base:** `83720ff`
- **Final HEAD:** `3e679ac079ff55d540e94b600f3aa3cee403955b`
- **Verdict:** **BRANCH APPROVED WITH RECORDED MANUAL BLOCKERS (NOT RELEASE CERTIFIED).**

## Review history

The initial final review at `ee6fe6743e18d0d46669692e5b4904b75b951101` found two Important defects:

1. Exceptions thrown by `DownloadHandle.poll()` were formatted directly into public task/event/UI error text and could expose raw credential-bearing exception detail.
2. `file_not_available` used English text in the engine task payload and desktop queue.

Commit `3e679ac079ff55d540e94b600f3aa3cee403955b` addresses both findings and is the approved final HEAD.

## I1 closure: poll exceptions are private, normalized, and redacted in technical logs

The fix routes `handle.poll()` exceptions through `redact_exception()`, classifies the safe technical text with `normalize_failure()`, and stores only the stable code plus fixed Chinese action text in `DownloadTask.error_message`. Public `download.failed` events receive only that normalized pair. A separate `download.poll_failed` log event retains the exception type and useful detail after central redaction.

Fresh independent probes planted synthetic token and Cookie labels in a throwing poll handle and checked the task API, task-list API, events API, diagnostics API, in-memory events, and desktop queue rendering. The synthetic values, raw exception type/detail, and old raw poll phrase were absent from every public/UI surface. Technical logs retained `RuntimeError`, the safe non-secret phrase, and `REDACTED` markers while omitting both planted values.

A non-secret connection failure still classifies as `network_unavailable`, proving that the branch preserves useful catalog categorization rather than collapsing every failure to unknown.

## I2 closure: availability failures use fixed Chinese action text

`file_not_available` is now a stable catalog code in both Python and C#. Both catalogs return the same Chinese action text:

> 下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。

The desktop queue now normalizes by `ErrorCode` instead of displaying `ErrorMessage`. Focused UI verification proved that the old English sentence, raw exception type/detail, and synthetic token/Cookie markers are absent; known and unknown failure codes render their catalog messages.

Fresh engine probes also confirmed that missing files and files outside the configured download root remain `file_not_available`, expose no `file_path`, set `file_available=false`, and are rejected by the engine file endpoint. An in-root existing file remains accepted. Focused desktop path tests continued to reject URL/UNC/outside-root/missing paths without launching Explorer and to require explicit activation for safe folder opening.

## Commit, report, and hygiene review

- `3e679ac` is confined to the I1/I2 engine/desktop fix, focused regressions, the implementation report, and this final review. No unrelated application scope was found.
- `final-branch-fix.md` accurately records RED/GREEN evidence, privacy surfaces, path behavior, and fresh full-suite totals. Its only sensitive-looking values are clearly synthetic test markers.
- `ee6fe67` remains documentation-only. `e1cc7ea` remains correctly scoped to DPAPI token encryption.
- All eight original task patch artifacts remain byte-identical to their recorded task ranges.
- `git diff --check` for the final commit and the current tree passes. Across the full Phase 2 range, excluding only the nested patch snapshots, the check passes; the snapshots retain valid unified-diff blank-context spaces needed for byte-identical artifacts.
- Uncommitted changes are documentation-only: the progress-ledger title BOM removal and this post-fix final-review update.
- No real secret or public redistribution artifact was found.

## Fresh full automated verification

| Command | Working directory | Result |
|---|---|---|
| `.venv\Scripts\python.exe -m pytest -q` | `musicdl-accessible/engine` | **PASS:** 206 passed, 0 failed, 1 pre-existing Starlette/httpx deprecation warning, in 5.65s |
| `dotnet build WindowsCore.sln -c Release` | `musicdl-accessible/desktop` | **PASS:** 0 warnings, 0 errors |
| `dotnet test WindowsCore.sln -c Release --no-build` | `musicdl-accessible/desktop` | **PASS:** 252/252 passed (Models 31, ApiClient 30, Presentation 191), 0 failed, 0 skipped |

Focused fresh probes additionally passed: the queue privacy/render test (1/1), engine task/API/event/diagnostics/path probe, and desktop unsafe-path/open-folder tests (5/5).

## Remaining blockers and release boundary

The recorded manual blockers remain explicit and unchanged: human keyboard-only completion, physical `Ctrl+Shift+C` delivery, full NVDA workflow confirmation, Narrator confirmation, High Contrast, and 100/125/150% DPI checks. The final audit correctly says **PARTIAL PASS / NOT RELEASE CERTIFIED**.

No Critical or Important implementation or documentation defect remains. The Phase 2 branch is approved with those recorded manual blockers and is not release certified.
