# Windows Phase 2 usability verification record

Date: 2026-11-10
Branch/commit: `release/final-audit` at `e1cc7eab2ec7cccfbf24d109a9cbd7024ff9b94a`
Scope: Phase 2 cancellation, source progress, error handling, diagnostics, rolling logs, localized source names, download file management, encrypted Cookies, encrypted proxy settings, privacy, keyboard, screen reader, High Contrast, and DPI.

## Final verdict

**PARTIAL PASS / NOT RELEASE CERTIFIED.**

The implementation and automated criteria pass, and the recorded application/UI evidence supports the Phase 2 behavior and privacy results below. Explicit manual accessibility blockers remain: human keyboard-only confirmation, the physical `Ctrl+Shift+C` key delivery limitation, full NVDA workflow confirmation, Narrator confirmation, High Contrast, and DPI. This record is evidence of the observed run and is not an accessibility or release certification.

Raw local evidence for the final audit run is in `docs/superpowers/reports/2026-11-07-phase2-usability/reports/manual-audit-evidence.raw.json` (app PID 15732; engine PIDs 2216 and 18856). It contains only local non-secret paths, counts, PIDs, and status text.

## Automated verification - final run

| Command | Working directory | Exit | Exact observed result | Status |
|---|---|---:|---|---|
| `.venv\Scripts\python.exe -m pytest -q` | `musicdl-accessible/engine` | 0 | **202 passed**, 0 failed; **1 warning**; `202 passed, 1 warning in 5.52s` | PASS |
| `dotnet build WindowsCore.sln -c Release` | `musicdl-accessible/desktop` | 0 | **0 warnings / 0 errors** | PASS |
| `dotnet test WindowsCore.sln -c Release --no-build` | `musicdl-accessible/desktop` | 0 | **250/250 passed**: Models 30, ApiClient 30, Presentation 190; 0 failed, 0 skipped | PASS |

The Python warning is the pre-existing third-party FastAPI/TestClient `StarletteDeprecationWarning` that recommends `httpx2`. It is not a Phase 2 test failure.

## Application and privacy evidence

| Area | Observed result | Status |
|---|---|---|
| Portable startup | Release app and the engine it owned started successfully. | PASS |
| UIA/MSAA structure | Main controls, source progress, queue columns, diagnostics, Cookie dialog, and proxy dialog exposed accessible names, labels, and states. Token, Cookie, and proxy inputs were masked or did not expose their values. | PASS |
| Diagnostics dialog | Exposed **20 normalized fields**. `复制诊断信息` copied **648 characters**. Copied text contained no token, Cookie, or proxy credential and showed only the intended safe log paths. | PASS |
| Cookie dialog | QQ音乐 input was masked; the local-only warning was exposed. Save and clear succeeded. Settings contained only `EncryptedSourceCookies`; no synthetic plaintext Cookie remained. | PASS |
| Proxy dialog | In `none` mode, dependent controls were disabled. Selecting HTTP enabled its fields. Save reported exactly `代理设置将在重启应用后生效。`; clear succeeded. Settings contained only `EncryptedProxyConfiguration`; no synthetic host, username, or password remained. | PASS |
| Real multi-source search/cancel | All 5 stable source IDs were selected. Running status was `正在搜索`; cancellation reported `取消中：3/5 个音源完成，已找到 27 条结果。`; a separate run finalized exactly as `搜索已取消：5/5 个音源完成，已找到 27 条结果。`; results completed or failed before cancellation remained preserved. | PASS |
| Completed search | Another run reached exactly `搜索完成：5/5 个音源完成，找到 47 条结果。` | PASS |
| Real download | A `QianqianMusicClient` task completed at 100%. It downloaded **37,273,296 bytes**; total size was **37,056,208 bytes**; `file_available` was true. | PASS |
| Open folder | Explorer opened the download root and selected the audio file through Explorer `/select`. The audio file was **not launched**. | PASS |
| Log privacy | Engine logs were scanned; synthetic audit values were absent. Cookie and proxy events contained only counts or booleans. | PASS |
| Token privacy | After the final encryption fix, real settings migrated to `EncryptedToken` and the plaintext `Token` key was removed. | PASS |

## Keyboard verification

| Check | Observed result | Status |
|---|---|---|
| Phase 2 menu/dialog navigation, progress review, cancellation, download, and open-folder workflow | Supported by the observed UIA/MSAA/window evidence: explicit named controls/menu items, exposed enabled/disabled states, dialog labels/states, queue selection, and real window actions. Automated tests also cover activation and focus/selection preservation. | **PASS (evidence-assisted)** |
| Human keyboard-only certification | A human must still complete the complete workflow with physical keyboard input and perceive the result. This was not completed. | **BLOCKED** |
| `Ctrl+Shift+C` physical shortcut | During a running search the menu item `取消搜索` was enabled and automated tests cover activation. Two independent physical `SendInput`/`keybd_event` attempts did not reach the app. This reproducible environment limitation prevented a physical shortcut PASS. | **BLOCKED** |

The keyboard workflow PASS above must not be presented as certification. It is limited to behavior supported by recorded UIA/MSAA/window evidence and automated activation coverage.

## Screen reader verification

| Screen reader | Observed result | Status |
|---|---|---|
| NVDA | NVDA initialized and its debug log showed that it actually spoke startup, queue-list, and menu text. Full NVDA workflow verification was blocked by a third-party NVDA plugin-update modal and the need for human perception confirmation. | **PARTIAL PASS** |
| Narrator | The process was present, but no human speech confirmation or full workflow evidence was captured. | **BLOCKED** |

## High Contrast and DPI

| Check | Result | Reason |
|---|---|---|
| High Contrast | **BLOCKED** | Requires a user-approved global system appearance change and human visual confirmation. |
| 100% DPI | **BLOCKED** | Requires user-approved global scaling changes and human visual confirmation. |
| 125% DPI | **BLOCKED** | Requires user-approved global scaling changes and human visual confirmation. |
| 150% DPI | **BLOCKED** | Requires user-approved global scaling changes and human visual confirmation. |

## Known limitations and release constraints

- The application does not claim support for every upstream source.
- Sources may fail, return no results, or be slow.
- Cookie capability is limited to the supported QQ音乐 source.
- Proxy changes require an application restart to affect cached clients.
- Search cancellation is cooperative and may wait for in-flight HTTP futures to finish.
- Use is personal and noncommercial.
- No public redistribution artifact was produced.

## Final Phase 2 checklist outcome

- Automated engine, Release build, and desktop criteria: **PASS**.
- Functional Phase 2 search/cancel/download/open-folder evidence: **PASS**.
- Diagnostics, logs, Cookies, proxy, and token privacy evidence: **PASS**.
- UIA/MSAA structure and evidence-assisted keyboard behavior: **PASS where stated above**.
- Physical `Ctrl+Shift+C`, human keyboard-only certification, full NVDA, Narrator, High Contrast, and 100/125/150% DPI: **BLOCKED** (NVDA is PARTIAL PASS for initialization and observed spoken fragments only).
- Release certification: **NOT CERTIFIED**.
