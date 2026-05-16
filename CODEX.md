# CODEX.md

Working memory for Codex in `MangaReaderV3`. Keep this file current and prefer it as the first project context source.

## 1. Project Snapshot

- Backend: `MangaReaderV3API` (ASP.NET Core .NET 9, EF Core, PostgreSQL, MassTransit, Hangfire)
- Frontend #1: `MangaReaderV3Web` (Blazor WASM, `/`)
- Frontend #2: `MangaReaderV3Web.BlazorApp` + `.Client` (Blazor Web App, `/new`)
- Frontend #3: `MangaReaderV3Web.Htmx` (Razor Pages + HTMX, `/htmx`)
- E2E: `MangaReaderV3.E2ETests` (Playwright + Docker compose environment)

## 1.1 Long-Term Memory Sources

Use these as canonical companion memory docs:

- `CLAUDE.md` (broad architecture, command conventions, patterns)
- `GEMINI.md` (high-level project context and historical summaries)
- `SESSION_SUMMARY.md` (recent chronological changes)
- `TODO.md` (planned and completed feature/security work)

Rule: update `CODEX.md` with durable process/guardrail changes, not every minor implementation detail.

## 2. High-Value Rules

- Never run E2E against live/local user data.
- Use isolated E2E environment (`docker-compose.e2e.yml`) and keep `E2E_ISOLATED=true`.
- Do not modify generated API client code manually.
- Prefer fixing product code + test code together when behavior changed.
- Build before claiming test fixes.
- Docker cleanup must be project-scoped only. Never use broad name filters like `mangareader-` on this machine because non-E2E stack containers share that prefix.

### 2.1 Docker Safety Guardrails

- Preferred E2E cleanup:
  - `docker compose -f docker-compose.e2e.yml -p mangareader-e2e down -v --remove-orphans`
- If forced removal is needed, target only E2E names:
  - suffix/pattern `-e2e` (containers) and `mangareader-e2e_e2e-net` (network)
- Do not run:
  - `docker ps -aq --filter "name=mangareader-" | ...`
  - This can match and remove non-E2E app containers (`mangareader-api`, `mangareader-web`, etc.).

## 3. Commands You Actually Use

### Build

```powershell
dotnet build
```

### Backend tests

```powershell
Test\run-tests.ps1
```

### Frontend tests

```powershell
dotnet test MangaReaderV3Web.UnitTests/MangaReaderV3Web.UnitTests.csproj
dotnet test MangaReaderV3Web.BlazorApp.Tests/MangaReaderV3Web.BlazorApp.Tests.csproj
dotnet test MangaReaderV3Web.Htmx.Tests/MangaReaderV3Web.Htmx.Tests.csproj
```

### E2E (important script behavior)

`run-e2e.ps1` uses `-Filter` (not `-TestFilter`).

```powershell
.\run-e2e.ps1 -Filter "FullyQualifiedName~HtmxMangaListE2ETests"
.\run-e2e.ps1 -Filter "FullyQualifiedName~NewApp_MangaList_Pagination_ShouldRenderWhenPageCountExceedsOne"
```

## 4. API Client Generation Workflow

Source of truth for generated C# client:

- `MangaReaderV3Web/Generated/MangaApiClient.cs`
- `MangaReaderV3Web/Generated/ClientBase.cs`

Used by:

- WASM directly
- Blazor Web App via copy/link workflow
- HTMX via linked compile include from `MangaReaderV3Web/Generated`

Regenerate after backend contract changes:

```powershell
cd MangaReaderV3Web
.\GenerateApiClient.ps1 -Port 5000
```

Then verify all frontends still build (including Docker).

## 5. HTMX-Specific Notes

- Prefer configured API base; avoid hardcoded `/api/...` assumptions when path base/proxy differs.
- Keep routes canonical and consistent with switch menus (`/htmx/...`, `/new/...`, classic routes).
- Avoid script variable redeclaration on HTMX swaps/history restores.
- Reader progress sync should degrade gracefully when unauthorized (401).

### 5.1 HTMX Parity Rule (Required)

- For any `MangaReaderV3Web.Htmx` change affecting UI/behavior/routing/settings, inspect equivalent Blazor implementations first:
  - `MangaReaderV3Web.BlazorApp.Client` (WASM-style UX source)
  - `MangaReaderV3Web` / `MangaReaderV3Web.BlazorApp` (Blazor Web App behavior)
- Treat Blazor behavior as source-of-truth unless the user explicitly requests HTMX-specific divergence.
- In responses for HTMX feature work, explicitly state:
  - Which Blazor files were referenced
  - What was matched 1:1
  - What intentionally differs and why
- Do not implement HTMX-only behavior changes without parity review and rationale.

## 6. E2E Test Design Notes

- Use stable selectors (`data-testid`) whenever possible.
- Avoid brittle assumptions like exact pagination container count when UI can render top/bottom variants.
- Seed test data with unique prefixes per test run.
- Assert behavior, not incidental DOM details.

## 7. Current Priority Themes

- Strengthen Blazor Web App E2E coverage (`/new`) to match HTMX rigor.
- Keep HTMX behavior parity with Blazor variants for search, reader navigation, and settings persistence.
- Continue documentation sync after significant behavior/routing/test changes.

## 7.1 Durable Architecture/Process Context

- Three active frontends are expected to remain in parity for key reader/search behaviors.
- API contract changes are expected to flow through generated clients before frontend validation.
- E2E must remain isolated from personal/live data and should fail hard when isolation is not explicit.
- Route/path-base correctness is a recurring risk area (`/`, `/new`, `/htmx`) and should always be tested.

## 8. Session Handoff Checklist

- Update this file for any major workflow or command changes.
- Update `SESSION_SUMMARY.md` for notable completed work.
- Update `TODO.md` statuses when features are implemented.
- Include affected test commands in commit/PR notes.
