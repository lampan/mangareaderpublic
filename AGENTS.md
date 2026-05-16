# AGENTS.md

Repository-level instructions for coding agents working in this project.

## HTMX Parity Rule (Required)

For any change in `MangaReaderV3Web.Htmx` that affects UI, behavior, routing, filters, sorting, reader interactions, or settings:

1. Inspect matching implementation first in:
   - `MangaReaderV3Web.BlazorApp.Client` (WASM-style UX source)
   - `MangaReaderV3Web` and/or `MangaReaderV3Web.BlazorApp` (Blazor Web App behavior)
2. Treat Blazor implementations as source-of-truth unless the user explicitly requests divergence.
3. In responses, state:
   - Which reference files were checked
   - What was matched 1:1
   - What intentionally differs and why
4. Do not implement HTMX-only behavior changes without parity review.

## Parity Test Rule

For HTMX behavior changes, add or update tests that assert parity with Blazor behavior where applicable (sorting, filters, navigation, reader behavior, settings persistence).

## Safety Rule for E2E Infrastructure

- E2E tests must run only in isolated E2E infrastructure.
- Never run E2E test data seeding or cleanup against live/local app databases.
- Docker cleanup commands must be project-scoped and must not target non-E2E containers.
