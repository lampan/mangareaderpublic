# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

MangaReaderV3 is a full-stack manga reading application with:

- **Backend**: ASP.NET Core 9.0 API with PostgreSQL, Entity Framework Core, and Hangfire/MassTransit for background processing
- **Frontend #1**: Blazor WebAssembly (`:5101`, `/`) — JWT auth, MudBlazor UI
- **Frontend #2**: Blazor Web App (`:5102`, `/new/`) — Server + WASM hybrid, same components
- **Frontend #3**: Razor Pages + HTMX (`:5103`, `/htmx/`) — Server-rendered HTML, DaisyUI/Tailwind, ~14KB JS
- **Architecture**: Message-driven file processing with distributed caching (Redis)

## Essential Commands

### Build & Run

```powershell
dotnet build                              # Build entire solution
cd MangaReaderV3API && dotnet run         # Run API
cd MangaReaderV3Web && dotnet run         # Run Frontend #1 (Blazor WASM, :5101)
cd MangaReaderV3Web.BlazorApp && dotnet run  # Run Frontend #2 (Blazor Web App, :5102)
cd MangaReaderV3Web.Htmx && dotnet run   # Run Frontend #3 (HTMX, :5103)
.\start-docker.ps1                        # Docker (full stack) - access at :8081 (gateway)
```

### Testing

```powershell
# Backend tests (recommended - filters output, excludes E2E)
Test\run-tests.ps1
Test\run-tests.ps1 -DetailedErrors -SaveOutput    # Detailed errors + save to file
Test\run-tests.ps1 -Filter "Category=Unit"         # By category: Unit|Integration|Services|Repository|Controller|Performance
Test\run-tests.ps1 -Filter "FullyQualifiedName~CacheServiceTests"  # By name

# Frontend #1 unit tests (bUnit - Blazor WASM)
dotnet test MangaReaderV3Web.UnitTests/MangaReaderV3Web.UnitTests.csproj

# Frontend #2 unit tests (bUnit - Blazor Web App)
dotnet test MangaReaderV3Web.BlazorApp.Tests/MangaReaderV3Web.BlazorApp.Tests.csproj

# Frontend #3 tests (unit + integration, WebApplicationFactory + AngleSharp)
dotnet test MangaReaderV3Web.Htmx.Tests/MangaReaderV3Web.Htmx.Tests.csproj

# E2E tests (requires Docker)
.\run-e2e.ps1                     # Full run
.\run-e2e.ps1 -Fast               # Skip rebuild
.\run-e2e.ps1 -Filter "Name"     # Filter tests
.\run-e2e.ps1 -Clean              # Clean rebuild
```

### Database Migrations

Migrations run automatically at startup (dev). NEVER manually execute SQL scripts.

```powershell
cd MangaReaderV3API
dotnet ef migrations add MigrationName    # Create migrations from API project (where DbContext lives)
.\verify-migrator.ps1                      # Verify migrations are healthy (run from root)
# Apply: MangaReaderV3.DbMigrator runs migrations at startup (Docker) or manually
```

## Architecture

### Backend Services (`MangaReaderV3API/Services/`)

| Service | Purpose |
|---------|---------|
| JwtService | JWT + refresh token management |
| MangaFileScanner | Directory scanning and file discovery |
| MangaPageService | Archive extraction and page serving (pooled handles) |
| CacheService | Redis caching with compression (>1KB) |
| ArchiveService | Multi-format archives (ZIP, RAR, 7z via SharpCompress) |
| MangaDirectoryWatcherService | File system monitoring + event publishing |
| MangaApiMetadataService | Orchestrator over registered `IMetadataProvider` implementations |
| NotificationHub (SignalR) | Real-time progress for long-running ops |
| SystemConfigService | Runtime config (singleton, DB-backed, ConcurrentDictionary cache) |

**Lifecycle**: Scoped (controllers, repos, business logic), Singleton (archive pool, cache, metrics, system config), Factory (`IDbContextFactory<AppDbContext>` for background jobs)

### Data Access (`MangaReaderV3API/Data/`)

- **Generic `DatabaseQuery<T>`**: Base class with AsyncLocal context reuse
- **Repositories**: `IMangaRepository` (DTO queries with filtering), `IFavoriteRepository`, `IReadingProgressRepository`, `IChapterGroupRepository`, `IMaintenanceRepository`, `IUserManagementRepository`, `ISystemConfigRepository`
- **Cache keys**: `manga:`, `manga_page:`, `manga_search:` prefixes for pattern invalidation
- **DbContext**: `IdentityDbContext<User>`, 35+ entities, optimized indexes (single, composite, GIN)

### Background Processing (MassTransit + Hangfire)

**MassTransit Consumers** (async job processing):
- `ScanDirectoryConsumer`, `ProcessMangaFileConsumer`, `ProcessMangaBatchConsumer`
- `ProcessMangaThumbnailConsumer`, `ProcessMangaMetadataConsumer`
- Maintenance: `RunHealthCheckConsumer`, `CleanOrphanedMangaConsumer`, `RepairCategoriesConsumer`, `ProcessFileDeletedConsumer`
- Transport: RabbitMQ (prod), In-memory (test)
- Retry: Incremental 3 attempts for transient errors (`DbUpdateException`, `TimeoutException`, `IOException`, `NpgsqlException`). **Do NOT rethrow 429s** — handle them in-consumer and return normally to avoid retry bursts.
- Per-consumer concurrency: use `ConsumerDefinition<T>` and register as `AddConsumer<T, TDefinition>()` — plain `AddConsumer<T>()` silently ignores the definition
- Observer: `JobHistoryObserver` (IConsumeObserver) tracks all jobs in DB with enriched details from consumers via `JobHistoryPayload`

**Hangfire Recurring**: metadata fetch (30min), directory scan (5min), stale job detection (15min)

**IMPORTANT**: Use `IPublishEndpoint.Publish<T>()` for all long-running/batch operations. Never execute directly.

### Frontend #1: Blazor WASM (`MangaReaderV3Web/`)

**Key Services** (`MangaReaderV3Web/Services/`):
- **MangaTransferService** (Singleton): LRU cache (150 items), stale-while-revalidate, prefetch on hover
- **SearchStateService**: Search filters and pagination
- **MangaService**: API facade (NSwag client + HttpClient fallback)

**Auth Flow**: Login -> JWT in localStorage -> `JwtHandler` DelegatingHandler attaches Bearer token -> 401 redirects

**HttpClients**: `"Auth"` (unauthenticated), `"MangaApi"` (authenticated via JwtHandler)

### Frontend #2: Blazor Web App (`MangaReaderV3Web.BlazorApp/`)

- Server host: `MangaReaderV3Web.BlazorApp/`, Client WASM: `MangaReaderV3Web.BlazorApp.Client/`
- Served at `/new/` via nginx gateway, uses `PathBase=/new` env var
- All links must use **relative paths** (no leading `/`) for PathBase compatibility
- `OperatingSystem.IsBrowser()` guards needed for JS interop during server pre-render
- Shares NSwag-generated client (`MangaApiClient.cs` copied from WASM project by `GenerateApiClient.ps1`)
- Admin pages not yet migrated — still in Frontend #1 only
- Docs: `docs/blazor-web-app.md`

### Frontend #3: HTMX (`MangaReaderV3Web.Htmx/`)

- Razor Pages + HTMX for partial HTML swaps, no WASM/Blazor
- Server-side HTMX service wrappers use NSwag-generated C# clients linked from `MangaReaderV3Web/Generated/`
- Cookie-based auth: session stores JWT, browser gets httpOnly session cookie
- DaisyUI v5 + Tailwind CSS v4 with custom `mangadark` theme
- HTMX partial detection: `HX-Request` header → return `Partial()` instead of `Page()`
- Docs: `docs/htmx-frontend.md`

### File Processing Pipeline

```
Directory Watch -> Scan Job -> File Enumeration -> Process File Job ->
Metadata Extraction -> Thumbnail Job -> Database Update -> Cache Invalidation
```

## Key Rules & Patterns

1. **Queue everything**: Use MassTransit (`IPublishEndpoint`) for file processing, scanning, thumbnails, metadata
2. **Never modify generated files**: `MangaReaderV3Web\Generated\MangaApiClient.cs`, `wwwroot\ts\mangaApiClient.ts`
3. **Manual mappers only**: Extension methods (`manga.ToDto()`) - NO AutoMapper in production
4. **C# 12+ features**: Primary constructors, collection expressions `[]`, pattern matching, null-coalescing
5. **E2E selectors**: Always use `data-testid` attributes, `GetByTestId` in Playwright tests
6. **Always test**: Run `Test\run-tests.ps1` before committing. Use `-DetailedErrors -SaveOutput` for debugging
7. **EF Core migrations only**: Never manual SQL. Create from `MangaReaderV3API`, apply via `MangaReaderV3.DbMigrator`
8. **Security**: JWT auth, HTTPS, proper CORS, never commit secrets
9. **Search before creating**: Always check what already exists before creating new files, projects, or dependencies. Use Glob/Grep first. Test projects: `MangaReaderV3Web.UnitTests` (WASM), `MangaReaderV3Web.BlazorApp.Tests` (BlazorApp), `MangaReaderV3Web.Htmx.Tests` (HTMX), `MangaReaderV3.E2ETests` (E2E), `Test/` (backend).

## Common Workflows

### Adding a New Entity
1. Model in `Models/` -> DbSet in `DbContext.cs` -> Configure relationships -> `cd MangaReaderV3API && dotnet ef migrations add Name` -> Repository -> Tests

### Adding a New API Endpoint
1. Controller in `Controllers/` -> Service in `Services/` -> XML comments for NSwag -> Tests in `Test/Controllers/` -> regenerate clients with `MangaReaderV3Web\GenerateApiClient.ps1`

### Adding a New Background Job
1. Message interface in `Data/Messaging/Messages/` -> Consumer in `Data/Messaging/Consumers/` -> Register in `Program.cs` -> Publish via `IPublishEndpoint` -> Track with `IPendingJobService`

### Adding a New Blazor Page
1. Page in `Pages/` with `@page` directive -> Inject services -> `AuthorizeView` for protected content -> API calls via `MangaService` or NSwag clients -> bUnit tests

## Testing Infrastructure

- **Backend**: xUnit + Testcontainers (PostgreSQL, Redis, RabbitMQ via shared Collection Fixtures)
- **Frontend #1 (Blazor WASM)**: bUnit — `MangaReaderV3Web.UnitTests/`
- **Frontend #2 (Blazor Web App)**: bUnit — `MangaReaderV3Web.BlazorApp.Tests/`
- **Frontend #3 (HTMX)**: xUnit + WebApplicationFactory + AngleSharp — `MangaReaderV3Web.Htmx.Tests/`
- **E2E**: Playwright with Docker
- **Test data**: `MangaTestDataGenerator` (Bogus library) - `SeedBasicTestData`, `SeedCustomTestData`, `SeedPerformanceTestData`
- **Integration tests**: Inherit `IntegrationTestBase`, use `[Collection("PostgreSqlContainer")]`

## Configuration

**Backend**: `appsettings.json` / `appsettings.Development.json` / `.env` (Docker)

Key settings: `MangaDirectoryWatcher:Directories`, `FileProcessingService:MangaFolderDirectory`, `FileProcessingService:ThumbnailDirectory`, `Database:ApplyMigrationsAtStartup`, `ArchivePool:MaxWarmFiles` (20), `MangaPageService:EnablePageCaching` / `PageCacheDurationMinutes` (30) / `PreGeneratePageThumbnailCount` (10)

## API Docs (when running)

- Swagger: `http://localhost:5002/api-docs`
- ReDoc: `http://localhost:5002/api-docs/redoc`
- Hangfire: `http://localhost:5002/hangfire` (admin only)

## NSwag Client Regeneration

```powershell
cd MangaReaderV3API && dotnet run --urls "http://localhost:5000"  # Start API
cd MangaReaderV3Web && .\GenerateApiClient.ps1 -Port 5000         # Generate clients
```

Outputs:

- `MangaReaderV3Web/Generated/MangaApiClient.cs`
- `MangaReaderV3Web/wwwroot/ts/mangaApiClient.ts`
- `MangaReaderV3Web.BlazorApp.Client/Generated/MangaApiClient.cs` (copied by script)

HTMX consumes `MangaReaderV3Web/Generated/MangaApiClient.cs` via linked compile include.

## Troubleshooting

- **Integration tests fail**: Ensure Docker is running (Testcontainers)
- **E2E tests fail**: `.\run-e2e.ps1 -Clean`
- **DB issues**: Do **not** run `down -v` unless you intentionally want to delete data. Run `.\scripts\docker-preflight.ps1`, verify pinned volumes exist, then restart with `docker compose up -d --build --force-recreate`.
- **Auth issues**: Check JWT secret matches, token not expired (60min), clear localStorage
- **Jobs stuck**: Check `/hangfire` dashboard, `IPendingJobService` for stuck "Running" state

## Project Structure

```
MangaReaderV3/
+-- MangaReaderV3API/           # Backend (Controllers, Services, Data/Context|Repositories|Messaging, Models, Migrations)
+-- MangaReaderV3Web/           # Frontend #1 - Blazor WASM (Pages, Services, Components, wwwroot, Generated)
+-- MangaReaderV3Web.BlazorApp/ # Frontend #2 - Blazor Web App (Server host + Client WASM)
+-- MangaReaderV3Web.Htmx/      # Frontend #3 - Razor Pages + HTMX (DaisyUI/Tailwind)
+-- Test/                       # Backend tests (run-tests.ps1)
+-- MangaReaderV3Web.UnitTests/      # Frontend #1 bUnit tests (Blazor WASM)
+-- MangaReaderV3Web.BlazorApp.Tests/# Frontend #2 bUnit tests (Blazor Web App)
+-- MangaReaderV3Web.Htmx.Tests/    # Frontend #3 tests (WebApplicationFactory + AngleSharp)
+-- MangaReaderV3.E2ETests/     # Playwright E2E tests
+-- MangaReaderV3.DbMigrator/   # Standalone migration tool
+-- docker-compose.yml, .env, *.ps1
```

## Development Guidelines

- .NET conventions: PascalCase types/methods, camelCase locals, `I` prefix for interfaces
- LINQ + lambdas, `async`/`await` for I/O, RESTful APIs with attribute routing
- Always use Context7 MCP for library/API documentation without being asked
