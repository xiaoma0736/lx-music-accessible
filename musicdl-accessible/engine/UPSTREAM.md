# Upstream lock

- Project: CharlesPikachu/musicdl
- Stable version: 2.14.0
- Stable source tag: v2.14.0
- Channel: stable
- Last reviewed: 2026-11-02
- Local integration: Engine Adapter only; no UI may import musicdl directly.
- Known issue: Single-source failures are returned under `SearchResponse.failures`.

## Upgrade rule

Do not upgrade stable until search, download start, task completion, cancellation, and all default five sources pass compatibility checks.
