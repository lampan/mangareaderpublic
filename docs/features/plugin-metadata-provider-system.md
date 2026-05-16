# Plugin-Based Metadata Provider System

## Overview

Introduce a pluggable metadata provider architecture so MangaReader can query multiple external sources, merge results, and apply metadata during queue processing and manual workflows.

---

## Goals

- Support multiple external metadata providers per manga.
- Keep provider logic isolated behind a common contract.
- Allow runtime enable/disable and ordering of providers.
- Support configurable throttling/rate limits per provider.
- Integrate cleanly with existing queue pipeline and job history.

---

## Non-Goals (Initial Phase)

- Hot-loading arbitrary third-party binaries at runtime.
- Full marketplace/distribution for plugins.
- Untrusted code execution without sandboxing.

---

## Core Architecture

### Provider Contract

Define a provider interface, for example:

- `Name` (stable provider id)
- `CanHandle(MangaContext)` (optional pre-filter)
- `SearchAsync(MetadataQuery, CancellationToken)`
- `FetchDetailsAsync(ProviderItemRef, CancellationToken)`
- `NormalizeResult(...)` (provider-specific to canonical DTO)

### Orchestrator

Add `MetadataProviderOrchestrator` that:

- Loads registered providers.
- Applies provider order/priority from config.
- Executes providers with timeout + cancellation.
- Enforces per-provider rate limits.
- Merges and scores candidate results.
- Returns selected result + provider trace data.

### Merge Strategy

- Use source confidence + field completeness scoring.
- Single-value fields use provider priority (higher-priority provider wins):
  - title, artist, language, cover URL, primary source URL.
- Multi-value fields use union + exact dedupe:
  - tags, groups, parodies, characters, related labels.
- Keep provenance per field (`SourceProvider`, `Confidence`).
- Support fallback when primary provider fails.

### Match Confidence Rules

- Require a high confidence threshold before auto-applying metadata.
- Below threshold:
  - keep provider candidates/results,
  - mark manga metadata as "needs review" for manual selection.
- Prefer exact external IDs when available; otherwise use strict similarity rules.

---

## Queue & Processing Integration

### Hook Points

- `ProcessMangaMetadataConsumer`: call orchestrator instead of a single source.
- Optional post-import enrichment step.
- Manual admin/user metadata refresh endpoint that re-runs orchestrator.

### Job Model

- Provider-agnostic fetch job type with provider id as a routing parameter.
- Persist provider execution details to `JobHistory.Details`.

---

## Configuration Model

Add config (SystemConfig-backed):

- Global toggle: `Metadata.Providers.Enabled`
- Provider order list: `Metadata.Providers.Order`
- Per-provider:
  - `Enabled`
  - `TimeoutMs`
  - `RequestsPerMinute` or `DelayMsBetweenRequests`
  - `RetryCount` / `RetryBackoffMs`
  - `MinAutoApplyConfidence`

### Default Operational Behavior

- New manga entries: query configured providers.
- Reprocessing/manual refresh/retries: use provider cache first when valid.
- Duplicate/same-hash manga can reuse cached provider responses to reduce repeated API calls.

---

## Caching Model

- Cache provider responses separately from final merged manga metadata.
- Suggested key: `(ProviderId, QueryFingerprintOrFileHash)`.
- Store:
  - raw provider payload,
  - normalized candidate set,
  - fetch timestamp + expiry.
- Purpose:
  - avoid repeated external calls during retries/reprocessing,
  - support re-merge when merge rules change,
  - improve diagnostics.

---

## Data Storage Model

- Keep canonical metadata in existing manga columns.
- Add provider extension storage for provider-specific fields:
  - JSON column (`jsonb`) or
  - extension table keyed by `(MangaId, ProviderId, Key)`.
- `SourceTag` remains high-level provenance; extension data stores richer provider-specific details.

---

## Plugin Loading Strategy

### Phase 1: Internal Plugin Model

- Register providers via DI from first-party assemblies.
- Keep all providers in trusted app code.

### Phase 2: External Plugin Assembly Loading

- Load providers from `Plugins/MetadataProviders/*.dll`.
- Validate manifests (id, version, capabilities).
- Initial trust model: trusted local admin only (self-hosted).
- No sandbox in initial phase; plugin failures must fail-safe and not crash processing pipeline.
- Optional future hardening:
  - signed plugins,
  - allowlist policies,
  - isolated process/container execution.

---

## Security & Reliability

- Circuit breaker per provider on repeated failures.
- Strict timeout/cancellation for external calls.
- No provider should block queue worker indefinitely.
- Structured logging with provider id + request correlation id.
- Sanitize provider output before persistence.

---

## Testing Plan

- Unit tests:
  - Provider contract adapters
  - Merge/scoring rules
  - Config parsing and provider selection
- Integration tests:
  - Queue consumer uses orchestrator
  - Rate limiting behavior
  - Fallback across multiple providers
- E2E tests:
  - Manual refresh from UI
  - Provider toggles/order reflected in behavior

---

## Phased Rollout

1. Introduce provider contract + orchestrator (single current provider adapter).
2. Add config toggles/order/throttling.
3. Add second provider adapter and merge logic.
4. Add UI for provider controls and diagnostics.
5. Add external plugin assembly loading (optional future phase).

---

## Open Questions (Remaining)

- Do we store provider cache in DB only, or support Redis + DB fallback?
- Which fields should always require manual confirmation regardless of confidence?
- Do we expose provider extension JSON directly via API DTOs, or keep admin/debug only?
