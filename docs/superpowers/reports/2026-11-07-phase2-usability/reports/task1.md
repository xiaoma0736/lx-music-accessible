# Task 1 Report: Engine search-job cancellation

## TDD evidence

- RED: `.\.venv\Scripts\python.exe -m pytest -q tests/test_search_job_cancellation.py`
  - Python 3.13.12.
  - Initial result: **6 failed**. Five manager tests failed with `AttributeError: 'SearchJobManager' object has no attribute 'cancel'`; the API test received route-level `404` instead of dependency-enforced `401`.
- GREEN: `.\.venv\Scripts\python.exe -m pytest -q tests/test_search_job_cancellation.py`
  - Final focused result: **7 passed, 1 warning**.
- Full suite (Python 3.13 environment activated, exact `python -m pytest -q`): **93 passed, 1 warning**.
- The warning is the repository's pre-existing FastAPI/TestClient `StarletteDeprecationWarning`.

## Files changed

- `musicdl-accessible/engine/engine/models.py`
- `musicdl-accessible/engine/engine/search_jobs.py`
- `musicdl-accessible/engine/engine/app.py`
- `musicdl-accessible/engine/tests/test_search_job_cancellation.py`
- `musicdl-accessible/engine/tests/test_search_job_manager.py` (snake_case field contract updated)
- Complete patch: `docs/superpowers/reports/2026-11-07-phase2-usability/diffs/task1.patch`

## Implementation summary

- Added cancelled job/source enum values and `cancel_requested` status fields.
- Added `SearchJobManager.cancel(search_job_id)` with existing `KeyError` behavior for missing jobs.
- Added authenticated `POST /search-jobs/{search_job_id}/cancel`, returning `202` and `SearchJobStatus`.
- Cancelled queued sources immediately; searching sources remain searching until their future finishes.
- Discarded late success/failure output, result counts, and failures after cancellation.
- Preserved results and failures that reached a terminal state before cancellation.
- Marked a cancellation-requested job `cancelled`, never `completed`, once all sources were terminal.

## Self-review

- **Completeness:** Covered all Task 1 interface and state-transition requirements, including authentication, missing-job behavior, late worker completion, queued worker startup, preserved terminal work, and final cancelled state.
- **Thread safety:** All mutable job/source state reads and writes are serialized by `SearchJobManager._lock`; adapter network work remains outside the lock.
- **Race conditions:** Lock acquisition linearizes completion versus cancellation. Work completed before cancellation is retained; work completing afterward is discarded. Queued workers that start after cancellation return without calling the adapter. Terminal-state guards prevent duplicate terminal counts or failures.
- **Privacy:** No token, Cookie, authorization header, credential, or proxy secret is logged or returned by the new path; cancellation failures add no raw exception text.
- **Behavior/focus:** Existing blocking search, incremental search, download, and snake_case JSON tests remain green. No desktop files or unrelated behavior were changed.
- **Overbuilding:** Implementation is limited to cooperative engine cancellation; no forced thread termination or unrelated runtime API was added.
- No independent reviewer subagent was available in this session, so this was a direct contract-based self-review.

## Concerns

- None blocking.
- Existing source failures still use the pre-Task 1 raw exception-message format; actionable redaction/normalization is intentionally deferred to the later error-catalog task.