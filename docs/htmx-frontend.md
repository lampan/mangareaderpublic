# HTMX Frontend (`MangaReaderV3Web.Htmx`)

The HTMX frontend is the third UI variant for MangaReaderV3. It uses Razor Pages + HTMX swaps instead of Blazor component rendering.

## Overview

- Project: `MangaReaderV3Web.Htmx/`
- Route prefix (via gateway): `/htmx/*`
- Direct container port: `3103`
- Stack: ASP.NET Core Razor Pages, HTMX, Tailwind + DaisyUI

## Architecture

```
Browser
  -> Nginx Gateway (/htmx/*)
    -> MangaReaderV3Web.Htmx
      -> MangaReaderV3API (/api/*)
```

- Server renders full pages for normal requests.
- HTMX requests (`HX-Request`) return partials for in-place updates.
- Search/filter/pagination state is query-string driven for URL persistence.
- API access is server-side via generated NSwag C# clients wrapped by HTMX services.

## Implemented Pages

- Library: `/htmx/manga`
- Manga detail: `/htmx/manga/{id}`
- Reader: `/htmx/read/{id}/{pageNum}`
- Login/Register/Logout
- Favorites
- Progress

## Reader Behavior

- Wheel page turn supports enable/disable toggle + boundary threshold.
- Works with top/bottom boundary detection before turning page.
- Scroll-based page turn returns user to top when moving forward.
- Includes site-version switching links to classic and Blazor Web App variants.

## Manga List Features

- Search + sort + category filtering via HTMX.
- Pagination with preserved filter/settings query state.
- Display settings modal:
  - Results per page (`12/24/48/96`)
  - Thumbnail scale
  - Grid margin
- Card click routes directly to reader; details button routes to detail page.

## Running

### Docker

Use existing compose stack and gateway:

```powershell
docker compose up -d --build
```

Then open:

- Gateway: `http://localhost:8081/htmx/manga`
- Direct: `http://localhost:3103/manga`

### Local project run

```powershell
cd MangaReaderV3Web.Htmx
dotnet run
```

## API Client Contract Updates

When backend API contracts change, regenerate clients from `MangaReaderV3Web` (not from HTMX):

```powershell
cd MangaReaderV3Web
.\GenerateApiClient.ps1 -Port 5002
```

Why this works for HTMX:

- `MangaReaderV3Web.Htmx` links `..\MangaReaderV3Web\Generated\MangaApiClient.cs`
- HTMX service wrappers (`Services/AuthApiClient.cs`, `Services/MangaApiClient.cs`) consume those generated interfaces/DTOs

After regeneration, rebuild/restart HTMX.

## Testing

### HTMX integration/unit tests

```powershell
dotnet test MangaReaderV3Web.Htmx.Tests/MangaReaderV3Web.Htmx.Tests.csproj
```

### HTMX E2E tests (isolated stack)

```powershell
.\run-e2e.ps1 -Filter "FullyQualifiedName~HtmxMangaListE2ETests|FullyQualifiedName~HtmxReaderE2ETests|FullyQualifiedName~HtmxVersionSwitchE2ETests"
```

E2E safety guard requires isolated env vars (set by `docker-compose.e2e.yml`).

## Notes

- This frontend is feature-focused for reading/list workflows and parity with existing readers.
- Admin dashboards remain in Blazor frontends.
