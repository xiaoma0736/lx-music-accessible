# Task 1 Independent Review: Engine search-job cancellation

Commit reviewed: `ea39f40fc76a1917ee38d5eb31090ac6f164b297`
Plan reference: Task 1 in `docs/superpowers/plans/2026-11-07-phase2-usability.md`
Design reference: Section 3 in `docs/superpowers/specs/2026-11-07-phase2-usability.md`

## Approval

**SPEC APPROVED**

**QUALITY APPROVED**

No Critical or Important findings were identified.

## Contract and implementation evidence

- `SearchJobState.cancelled` and `SearchJobSourceState.cancelled` were added, along with snake_case `cancel_requested` fields on job and source snapshots.
- `SearchJobManager.cancel()` retains the manager's existing missing-job `KeyError`, which the route converts to the existing `not_found` response.
- Under `self._lock`, cancellation marks only queued sources cancelled immediately. Searching sources stay `searching` with `cancel_requested = true`; completed and failed source work/results/failures are not overwritten.
- Worker startup, successful completion, and failure completion all recheck the job/source state under the same lock. A queued worker that starts after cancellation returns before invoking the adapter; late successful or failed work from a searching source is discarded and the source becomes `cancelled` with no result or failure added.
- Unknown requested sources begin as terminal `failed` records and are not submitted to workers. Cancellation therefore does not turn their preserved `unknown_source_requested` failures into cancelled successes. Already-cancelled workers cannot increment terminal counts again because status transitions are guarded.
- The terminal counter is only incremented by a queued-to-cancelled transition or one searching-to-terminal transition. A cancellation-requested job is set to `cancelled`, never `completed`, when all requested sources are terminal. A job already terminal when cancel arrives is immediately reclassified as cancelled while preserving accumulated work, matching the plan's cancellation-requested terminal rule.
- `POST /search-jobs/{search_job_id}/cancel` is protected by `Depends(authorized)`, returns HTTP 202, uses the existing error envelope for missing jobs, and returns `SearchJobStatus`; model tests cover snake_case fields.
- The change is limited to cooperative cancellation. It does not alter blocking `/search`, source selection, normal incremental-job completion/failure paths, downloads, or desktop behavior.
- All mutable job/source state is accessed while holding `SearchJobManager._lock`; adapter work remains outside the lock, and snapshots deep-copy returned data. This lock ordering linearizes cancellation against worker completion and avoids the late-result race.
- No token, Cookie, authorization header, credential, proxy password, or raw cancellation exception is logged or returned by the new route.

## Findings

### Minor

1. **Cancellation tests do not directly combine unknown sources with a still-running source, nor call cancel twice.**
   - Evidence: the cancellation suite covers queued startup, late success/failure, preserved terminal work, completed-job cancellation, missing jobs, and route authentication, while unknown-source normalization is covered separately in `test_search_job_manager.py`.
   - Assessment: implementation guards are correct under the lock, so this is not approval-blocking.
   - Recommended follow-up: add compact tests asserting an unknown source remains `failed` with its original failure after another source cancels, and repeated cancellation remains idempotent with unchanged counters/results.

### Advisory

1. `git show --check` reports trailing whitespace in the generated `diffs/task1.patch` artifact; `git diff --check` for the application changes is clean. This does not affect behavior.

## Verification

- Python: `3.13.12` via the engine virtual environment.
- Focused review run:
  - Command: `python -m pytest -q tests/test_search_job_cancellation.py tests/test_search_job_manager.py tests/test_source_selection.py`
  - Result: **19 passed, 1 warning** (`StarletteDeprecationWarning`, pre-existing).
- Full engine suite:
  - Command: `python -m pytest -q`
  - Result: **93 passed, 1 warning**.

## Conclusion

The implementation satisfies the Task 1 cancellation contract without regressing existing engine behavior, within the Python 3.13/FastAPI/Pydantic v2 constraints and without privacy violations.
