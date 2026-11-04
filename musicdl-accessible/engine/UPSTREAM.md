# Upstream lock

- Project: CharlesPikachu/musicdl
- Stable version: 2.14.0
- Stable source tag: not tagged
- Commit: e5c3bd51b518642c24027921e63f482865809b61
- Source URL: https://github.com/CharlesPikachu/musicdl/tree/e5c3bd51b518642c24027921e63f482865809b61
- Channel: stable
- Last reviewed: 2026-11-04
- Local integration: Engine Adapter only; no UI may import musicdl directly.
- Known issue: Single-source failures are returned under `SearchResponse.failures`.

## Upgrade rule

Do not upgrade stable until search, download start, task completion, cancellation, and all default five sources pass compatibility checks.
