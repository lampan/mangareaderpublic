# MangaReaderV3

A self-hosted manga reader built as a portfolio piece. One ASP.NET Core 9 API, three interchangeable web frontends (Blazor WebAssembly, Blazor Web App, and Razor Pages + HTMX), and a full Docker stack with PostgreSQL, Redis, and RabbitMQ.

The three frontends all consume the **same** OpenAPI spec, so you can compare three different web stacks against an identical backend.

---

## Quickstart

Requirements: [Docker Desktop](https://www.docker.com/products/docker-desktop/) (or Docker Engine + Compose v2).

```powershell
git clone <this-repo> && cd <this-repo>
.\start-docker.ps1
```

That's it. The script pins external Docker volumes, brings up the stack, and waits for everything to be healthy. Open the gateway URL it prints (default `http://localhost:38081`) and log in with the seeded admin account below.

Drop your manga files (`.zip`, `.cbz`, `.rar`, `.cbr`) into the `Manga/` folder that the stack creates on first run. The watcher picks them up within a minute and the file processor extracts metadata, generates thumbnails, and persists everything to Postgres.

### Default credentials

| | |
| --- | --- |
| Admin email | `admin@example.com` |
| Admin password | `SecurePassword123!` |

**Change these before exposing the app to anyone but yourself.** Edit `.env` at the repo root and restart the API container:

```powershell
docker compose up -d --force-recreate api
```

### Management CLI

There's a single-file control plane at `manage.ps1` (and `manage.sh` for bash) that wraps the lifecycle, config, API, and test commands you'll use day-to-day:

```powershell
.\manage.ps1                              # interactive prompt
.\manage.ps1 status                       # containers + API health
.\manage.ps1 logs api -Follow             # tail the API container
.\manage.ps1 config set ADMIN_PASSWORD newpass123
.\manage.ps1 api login admin@example.com SecurePassword123!
.\manage.ps1 api get /api/Manga           # authenticated request, JSON-formatted
.\manage.ps1 test -Filter "Category=Unit"
.\manage.ps1 help                         # full command list
```

The interactive prompt (run with no args) accepts the same commands, so you can iterate without re-paying PowerShell startup cost.

### Default ports (override via `.env`)

| Service | Port | Variable |
| --- | --- | --- |
| Gateway (start here) | 38081 | `GATEWAY_PORT` |
| Blazor WASM frontend | 5101 | `FRONTEND_PORT` |
| Blazor Web App frontend | 5102 | `BLAZOR_FRONTEND_PORT` |
| HTMX frontend | 5103 | `HTMX_FRONTEND_PORT` |
| API | 5002 | `API_PORT` |
| Postgres | 5433 | `POSTGRES_PORT` |
| Redis | 16379 | `REDIS_PORT` |
| RabbitMQ AMQP | 5673 | `RABBITMQ_PORT` |

---

## What it does

- **Browse and read manga** from `.zip`, `.cbz`, `.rar`, `.cbr` archives. The reader streams pages on demand; no need to pre-extract anything.
- **Auto-detect new files** via a directory watcher. Drop a new archive in the folder and it shows up in the library within ~60 seconds.
- **Per-user reading progress** — JWT-backed accounts, last page tracked automatically, history view at `/progress`.
- **Chapter groups** — link related manga together as a series; the reader gets Prev/Next chapter buttons.
- **Search** with autocomplete across tags, artists, authors, series, and titles.
- **Favorites** with custom categories.
- **Pluggable metadata providers** — `IMetadataProvider` interface lets you wire in external sources (AniList, MangaDex, etc.) so each manga can be enriched with cover art, tags, and descriptions. No providers are wired by default; the seam is there.
- **Real-time progress** for long-running jobs (backups, bulk scans) via SignalR.
- **Admin tools** — user management, queue/job monitoring, cache inspection, system configuration with audit history, maintenance dashboard.

---

## The three frontends

| Frontend | Path | Stack | Bundle |
| --- | --- | --- | --- |
| **Blazor WebAssembly** | `/` | Blazor WASM + MudBlazor | ~2-3 MB (gzip Brotli) |
| **Blazor Web App** | `/new/` | Blazor Server + WASM hydration + MudBlazor | smaller initial, hydrates after first paint |
| **HTMX** | `/htmx/` | Razor Pages + HTMX + DaisyUI/Tailwind | ~14 KB JS total |

All three are functionally equivalent for end-user features (browse, read, favorite, track progress, search). Pick the one that matches the stack you want to evaluate. The HTMX frontend is the smallest by far if you care about cold-start time on low-end devices.

---

## Architecture

```text
┌──────────────┐   ┌──────────────┐   ┌──────────────┐
│  Blazor WASM │   │ Blazor Web   │   │  HTMX +      │
│  frontend    │   │ App frontend │   │  Razor Pages │
└──────┬───────┘   └──────┬───────┘   └──────┬───────┘
       │                  │                  │
       └──────────────────┴──────────────────┘
                          │
                  ┌───────▼────────┐
                  │ Nginx gateway  │
                  └───────┬────────┘
                          │
              ┌───────────▼───────────┐
              │  ASP.NET Core 9 API   │
              │  + EF Core            │
              │  + MassTransit        │
              │  + Hangfire           │
              └─┬───────┬───────┬─────┘
                │       │       │
         ┌──────▼──┐ ┌──▼──┐ ┌──▼─────┐
         │Postgres │ │Redis│ │RabbitMQ│
         └─────────┘ └─────┘ └────────┘
```

- **API**: ASP.NET Core 9.0, EF Core, Identity + JWT auth, NSwag-generated OpenAPI clients.
- **File processing**: `MassTransit` consumers handle scan / process / thumbnail / metadata jobs, RabbitMQ as transport, in-memory in tests.
- **Recurring jobs**: `Hangfire` scheduler (directory scan, health check, orphan check, stale-job detection).
- **Cache**: Redis with automatic compression for payloads >1KB.
- **Database**: PostgreSQL 16 with 35+ entities, optimized indexes (single, composite, GIN for search).

A more detailed system diagram lives in `system-architecture-diagram.svg`.

### Pluggable metadata provider seam

The API exposes an `IMetadataProvider` interface and an orchestrator (`MangaApiMetadataService`) that walks all registered providers, queries them in priority order, merges results, and applies the winning candidate. No concrete providers ship with this showcase, but adding one (e.g. AniList) is a single class + one DI registration. See `docs/features/plugin-metadata-provider-system.md` for the design.

---

## Configuration

Everything lives in `.env` at the repo root. The most useful knobs:

```bash
# Credentials — CHANGE THESE before exposing the app anywhere
ADMIN_EMAIL=admin@example.com
ADMIN_PASSWORD=SecurePassword123!
DB_PASSWORD=mangapassword
RABBITMQ_PASSWORD=mangapassword

# JWT signing key — leave blank to auto-generate on first API start.
# The generated value is persisted to the api-data Docker volume so
# it survives restarts. Set explicitly only if you want to share a
# secret across multiple instances or rotate manually.
JWT_SECRET=

# Filesystem paths (relative to .env file)
MANGA_FOLDER_HOST_PATH=./Manga
THUMBNAIL_HOST_PATH=./Thumbnails
# Optional second library — leave blank to skip
EXTERNAL_MANGA_HOST_PATH=./ExternalManga

# Ports (see table above)
GATEWAY_PORT=38081
API_PORT=5002
# ...
```

After changing `.env`, recreate the affected containers:

```powershell
docker compose up -d --force-recreate
```

### Runtime settings (no restart)

Most non-credential settings — cache TTLs, scan intervals, retry policies, file-processing limits — are exposed in the admin UI at `/admin/configuration`. Changes take effect immediately, with full audit history. Only settings marked **Requires Restart** need a container recreate.

---

## Build your own frontend

The API exposes a full OpenAPI 3 spec at `/api-docs/v1/swagger.json` while the stack is running. Generate a typed client in any language:

```bash
# TypeScript / JavaScript
npx openapi-typescript-codegen \
  --input http://localhost:5002/api-docs/v1/swagger.json \
  --output ./src/api

# Python
openapi-generator-cli generate \
  -i http://localhost:5002/api-docs/v1/swagger.json \
  -g python \
  -o ./api-client
```

See [openapi-generator.tech](https://openapi-generator.tech/docs/generators) for the full list of supported languages.

### Auth flow

Most read endpoints are public. For user-specific or admin features:

1. `POST /api/Auth/login` with `{ "email": "...", "password": "..." }`
2. Copy the `token` from the response
3. Add `Authorization: Bearer <token>` to subsequent requests
4. Use `POST /api/Auth/refresh-token` with your `refreshToken` to renew without re-logging in (tokens expire after 60 minutes)

### Key endpoints

| Endpoint | Description |
| --- | --- |
| `GET /api/Manga` | List manga (filtering, sorting, pagination) |
| `GET /api/Manga/{id}` | Manga details |
| `GET /api/Manga/{id}/page/{page}` | Stream a page image |
| `GET /api/Category` | List categories |
| `GET /api/ChapterGroup` | List chapter groups |
| `POST /api/Manga/{id}/view` | Increment view count |

---

## Development (without Docker)

You'll still need Postgres, Redis, and RabbitMQ — easiest is to run them via Docker even if you run the .NET projects on the host:

```powershell
docker compose up -d postgres redis rabbitmq
```

Then run the API and a frontend on the host:

```powershell
# Terminal 1 — API on http://localhost:5002
cd MangaReaderV3API
$env:POSTGRES_PORT=5433; $env:REDIS_PORT=16379; $env:RABBITMQ_PORT=5673
$env:ASPNETCORE_ENVIRONMENT="Development"
dotnet run

# Terminal 2 — pick a frontend
cd MangaReaderV3Web         # Blazor WASM
cd MangaReaderV3Web.BlazorApp # Blazor Web App
cd MangaReaderV3Web.Htmx     # HTMX
dotnet run
```

### Regenerating API clients

When backend contracts change, regenerate the typed clients from a running API:

```powershell
cd MangaReaderV3Web
.\GenerateApiClient.ps1 -Port 5002
```

This updates `Generated/MangaApiClient.cs` (consumed by all three frontends) and `wwwroot/ts/mangaApiClient.ts`.

---

## Testing

```powershell
# Backend (xUnit + Testcontainers — requires Docker for Postgres/Redis/RabbitMQ)
.\Test\run-tests.ps1

# Frontend unit tests (bUnit / WebApplicationFactory)
dotnet test MangaReaderV3Web.UnitTests
dotnet test MangaReaderV3Web.BlazorApp.Tests
dotnet test MangaReaderV3Web.Htmx.Tests

# End-to-end (Playwright, requires Docker)
.\run-e2e.ps1
```

The full suite is ~1300 tests. Backend integration tests share a single PostgreSQL Testcontainer via collection fixtures, so they're fast despite hitting a real database.

---

## Project structure

```text
MangaReaderV3/
├── MangaReaderV3API/              # Backend (Controllers, Services, Data, Migrations)
├── MangaReaderV3Web/              # Frontend #1 — Blazor WASM
├── MangaReaderV3Web.BlazorApp/    # Frontend #2 — Blazor Web App (server host)
├── MangaReaderV3Web.BlazorApp.Client/  #                  (client WASM)
├── MangaReaderV3Web.Htmx/         # Frontend #3 — Razor Pages + HTMX
├── MangaReaderV3.DbMigrator/      # Standalone EF migration runner
├── Test/                          # Backend tests
├── MangaReaderV3Web.UnitTests/    # Blazor WASM tests (bUnit)
├── MangaReaderV3Web.BlazorApp.Tests/   # Blazor Web App tests (bUnit)
├── MangaReaderV3Web.Htmx.Tests/        # HTMX tests (WebApplicationFactory)
├── MangaReaderV3.E2ETests/        # Playwright E2E
├── docs/                          # Architecture and feature notes
├── docker-compose.yml             # Main stack
├── .env                           # Configuration (you edit this)
└── start-docker.ps1               # One-command bootstrap
```

---

## Troubleshooting

| Problem | Fix |
| --- | --- |
| Containers won't start | Run `.\scripts\docker-preflight.ps1` to check the pinned volumes exist |
| 502 from gateway after restart | Restart the gateway: `docker compose restart gateway` (nginx caches upstream DNS) |
| Auth keeps failing | Check `JWT_SECRET` in `.env` (leave blank to auto-generate). Clear browser storage. |
| Backend tests fail | Make sure Docker is running (Testcontainers needs it) |
| Manga not appearing | Check the directory watcher logs in the API container; verify your file extension is in `appsettings.json` `MangaDirectoryWatcher:SupportedExtensions` |

---

## License

[Add your license of choice here — MIT is a common default for portfolio repos.]
