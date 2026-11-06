# musicdl Accessible Search Job Streaming Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement task-by-task. Steps use checkbox syntax.

**Goal:** Let the Windows client create a background search job, poll per-source progress, and append completed results without stealing focus.

**Architecture:** Add an in-memory `SearchJobManager` behind the Python engine, expose authenticated create/get job APIs, then replace only the WinForms presenter workflow with job creation and one-second polling. The existing blocking `/search` endpoint remains compatible.

**Tech Stack:** Python 3.13, FastAPI, Pydantic v2, pytest; .NET Framework 4.8, C# 7.3, WinForms, HttpClient, Newtonsoft.Json, xUnit.

## Global Constraints

- Keep all UI-facing JSON keys in snake_case.
- Protect every search-job endpoint with `X-Engine-Token`.
- Search one enabled source per worker; one source failure must not affect other sources.
- Timer polling must never move keyboard focus, clear user selection, or trigger downloads.
- Every actionable control keeps its current `AccessibleName` and keyboard behavior.
- UI must deduplicate songs by `song_id`.
- Do not implement search cancellation, per-page streaming, or persistent search history in this plan.
- Maintain personal/noncommercial scope and create no redistribution artifacts.

## File Structure

```text
musicdl-accessible/engine/engine/models.py
musicdl-accessible/engine/engine/search_jobs.py
musicdl-accessible/engine/engine/app.py
musicdl-accessible/engine/tests/test_search_job_manager.py
musicdl-accessible/engine/tests/test_search_job_api.py
musicdl-accessible/desktop/src/Desktop.Models/SearchModels.cs
musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs
musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs
musicdl-accessible/desktop/src/Desktop.UI/Presentation/IMainView.cs
musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs
musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs
musicdl-accessible/desktop/tests/
docs/musicdl-accessible/windows-client-verification.md
```

---

### Task 1: Define search-job models and manager

**Files:**
- Modify: `musicdl-accessible/engine/engine/models.py`
- Create: `musicdl-accessible/engine/engine/search_jobs.py`
- Create: `musicdl-accessible/engine/tests/test_search_job_manager.py`

**Interfaces:**
- `SearchJobSourceStatus(source, status, result_count, error_message=None)`
- `SearchJobStatus(search_job_id, keyword, state, sources, results, failures, completed_source_count, total_source_count, result_count)`
- `SearchJobCreated(search_job_id, state)`
- `SearchJobManager(adapter)`
- `SearchJobManager.start(keyword, limit_per_source, sources=None, unknown_sources=None) -> SearchJobCreated`
- `SearchJobManager.get(search_job_id) -> SearchJobStatus`
- Valid source states: `queued`, `searching`, `completed`, `failed`.
- Valid job states: `running`, `completed`.

Requirements:
- Manager stores jobs in memory and assigns UUID hex IDs.
- `sources=None` uses adapter-enabled sources.
- Unknown sources immediately become failed status with `unknown_source_requested`.
- One coordinator thread runs each valid source in a `ThreadPoolExecutor`.
- The manager updates shared state under `threading.Lock`.
- Calls `adapter.search(keyword, limit, [source])` for each source.
- Missing or failed source becomes isolated failure; other sources continue.
- `SearchPage.records` are created by the adapter so completed songs remain downloadable.
- `completed` means every requested source finished; source failures do not make the job state `failed`.

- [ ] Write manager tests for initial snapshot, source completion, failure isolation, unknown sources, duplicate source requests, and result counts.
- [ ] Run focused tests and verify failure because `engine.search_jobs` does not exist.
- [ ] Implement models and manager.
- [ ] Run focused tests; expect all pass.
- [ ] Run full engine suite; expect all pass.
- [ ] Commit: `feat(engine): add per-source search job manager`.

---

### Task 2: Expose authenticated search-job API

**Files:**
- Modify: `musicdl-accessible/engine/engine/app.py`
- Create: `musicdl-accessible/engine/tests/test_search_job_api.py`

**Interfaces:**
- Optional factory argument: `search_job_manager: SearchJobManager | None = None`.
- If omitted, create one from the selected adapter.
- `POST /search-jobs`
  - Request: existing `SearchRequest`.
  - Response: `SearchJobCreated`.
  - HTTP 202.
- `GET /search-jobs/{search_job_id}`
  - Response: `SearchJobStatus`.
  - Missing ID returns `404` and code `not_found`.

Requirements:
- Reuse existing source resolution and token authorization.
- Add unknown source failures without sending those sources to the adapter.
- Keep existing `/search` endpoint unchanged.

- [ ] Write API tests for auth, creation, polling, missing job, unknown source isolation, and completed snapshots.
- [ ] Verify tests fail before implementation.
- [ ] Implement routes and optional dependency injection.
- [ ] Run full engine suite; expect all pass.
- [ ] Commit: `feat(engine): expose searchable per-source job api`.

---

### Task 3: Add desktop models and API client methods

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.Models/SearchModels.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/IEngineClient.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.ApiClient/EngineClient.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.Models.Tests/EngineModelTests.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.ApiClient.Tests/EngineClientTests.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeEngineClient.cs`

**Interfaces:**
```csharp
public sealed class SearchJobCreated
{
    [JsonProperty("search_job_id")] public string SearchJobId { get; set; }
    [JsonProperty("state")] public string State { get; set; }
}

public sealed class SearchJobSourceStatus
{
    [JsonProperty("source")] public string Source { get; set; }
    [JsonProperty("status")] public string Status { get; set; }
    [JsonProperty("result_count")] public int ResultCount { get; set; }
    [JsonProperty("error_message")] public string ErrorMessage { get; set; }
}

public sealed class SearchJobStatus
{
    [JsonProperty("search_job_id")] public string SearchJobId { get; set; }
    [JsonProperty("keyword")] public string Keyword { get; set; }
    [JsonProperty("state")] public string State { get; set; }
    [JsonProperty("sources")] public SearchJobSourceStatus[] Sources { get; set; }
    [JsonProperty("results")] public Song[] Results { get; set; }
    [JsonProperty("failures")] public SourceFailure[] Failures { get; set; }
    [JsonProperty("completed_source_count")] public int CompletedSourceCount { get; set; }
    [JsonProperty("total_source_count")] public int TotalSourceCount { get; set; }
    [JsonProperty("result_count")] public int ResultCount { get; set; }
}

Task<SearchJobCreated> StartSearchJobAsync(SearchRequest request, CancellationToken cancellation);
Task<SearchJobStatus> GetSearchJobAsync(string searchJobId, CancellationToken cancellation);
```

- [ ] Add snake_case model tests.
- [ ] Add fake-client properties/collections.
- [ ] Add HttpClient tests for POST create and GET status, path and auth header.
- [ ] Verify focused tests fail first.
- [ ] Implement client methods and models.
- [ ] Run API/model tests and full build.
- [ ] Commit: `feat(windows): add search job api client`.

---

### Task 4: Add presenter job workflow and incremental view contract

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/IMainView.cs`
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Presentation/MainPresenter.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/FakeMainView.cs`
- Modify: `musicdl-accessible/desktop/tests/Desktop.Presentation.Tests/MainPresenterTests.cs`

**Interfaces:**
- `void AppendSearchResults(IReadOnlyList<Song> songs);`
- `bool MainPresenter.IsSearchRunning { get; }`
- `Task<bool> StartSearchAsync();`
- `Task PollSearchAsync();`

Presenter behavior:
1. `StartSearchAsync` uses the existing busy-state guard.
2. Validate keyword and selected sources.
3. Clear old search results.
4. Set initial status `正在搜索：0/{total} 个音源完成，已找到 0 条结果。`
5. Start the engine job and retain its ID.
6. Leave busy state active while the job runs.
7. Return `true` only if polling should start.
8. `PollSearchAsync` uses an interlocked poll guard.
9. Fetch the job snapshot.
10. Deduplicate returned songs by `song_id`, call `AppendSearchResults` only for unseen songs, and update status.
11. On `state == "completed"`, show final status, clear busy state, and allow the UI timer to stop.
12. On polling/client failure, show readable transport-safe error, clear busy state, and allow the UI timer to stop.

Status wording:
- Running: `正在搜索：{completed}/{total} 个音源完成，已找到 {result_count} 条结果。`
- Completed, no failures: `搜索完成：{completed}/{total} 个音源完成，找到 {result_count} 条结果。`
- Completed with failures: append `；{failure_count} 个音源失败：SourceA、SourceB。`

- [ ] Add fake-view append tracking and focus-preservation evidence.
- [ ] Write presenter tests for start, poll, merge, deduplication, completion, failures, polling errors, and busy behavior.
- [ ] Verify tests fail first.
- [ ] Implement presenter workflow and view method.
- [ ] Preserve legacy `SearchAsync` API and existing queue workflow.
- [ ] Run presentation tests and full build.
- [ ] Commit: `feat(windows): poll incremental search jobs`.

---

### Task 5: Wire WinForms timer, accessible list updates, and verify

**Files:**
- Modify: `musicdl-accessible/desktop/src/Desktop.UI/Forms/MainForm.cs`
- Modify: `docs/musicdl-accessible/windows-client-verification.md`

**Requirements:**
- Add `_searchTimer` with `Interval = 1000` and `Enabled = false`.
- Start it after `StartSearchAsync` returns `true`.
- Tick calls `PollSearchAsync` and stops only when `IsSearchRunning` is false.
- Timer must not run after form close.
- Implement `AppendSearchResults` with `ListView.BeginUpdate` / `EndUpdate`.
- Add only songs whose `SongId` is not already present.
- Preserve current focus and selected song IDs while appending.
- Do not call `Select()`, `Focus()`, or `EnsureVisible()` from polling.
- Existing status setter continues UIA polite notification.

Manual smoke:
1. Start engine and app.
2. Search a real keyword with at least two enabled sources.
3. Observe progress status changes.
4. Observe results appear before all sources finish.
5. Confirm selection/focus are not stolen.
6. Confirm final status and that the search timer stops.
7. Confirm no source failure breaks other results.

- [ ] Implement WinForms timer and append behavior.
- [ ] Add non-visible form tests for append/deduplication/selection preservation.
- [ ] Run `dotnet build WindowsCore.sln -c Debug`; expect zero warnings/errors.
- [ ] Run `dotnet test WindowsCore.sln -c Debug --no-build`; expect all pass.
- [ ] Run full engine suite; expect all pass.
- [ ] Run real search smoke and record counts/elapsed time/failures in the verification record.
- [ ] Keep all manual NVDA/Narrator/keyboard/High Contrast/DPI checks PENDING unless personally performed.
- [ ] Commit: `feat(windows): display incremental search results`.

---

## Completion Checklist

- [ ] `/search-jobs` returns a job ID immediately.
- [ ] Completed sources are visible before the full search completes.
- [ ] Failed sources remain isolated.
- [ ] UI deduplicates by `song_id`.
- [ ] Polling preserves keyboard focus and selection.
- [ ] UI timer stops after completion.
- [ ] Blocking `/search` still works for compatibility.
- [ ] All automated suites pass.
- [ ] No manual accessibility check is claimed PASS without observation.
