# Blazor Web App (New Frontend)

The Blazor Web App is the second frontend for MangaReaderV3, running alongside the original Blazor WASM app. It uses the .NET 9 Blazor Web App template with server pre-rendering and WebAssembly interactivity, providing near-instant initial page loads while maintaining full client-side interactivity.

## Architecture

```
Browser Request
    |
    v
Nginx Gateway (:38081)
    |
    +-- /new/*  -->  MangaReaderV3Web.BlazorApp (:3102)
    |                  Server pre-renders HTML, then hydrates with WASM
    |                  MangaReaderV3Web.BlazorApp.Client (WASM components)
    |
    +-- /*      -->  MangaReaderV3Web (classic WASM, :3101)
    |
    +-- /api/*  -->  MangaReaderV3API (:5002)
```

### Two Projects

| Project | Role |
|---------|------|
| `MangaReaderV3Web.BlazorApp/` | ASP.NET Core server host. Handles SSR, serves static files, reverse-proxies `/api/*` to the backend API. |
| `MangaReaderV3Web.BlazorApp.Client/` | WASM component library. Contains all `.razor` pages, services, models, and identity code. Runs in the browser after hydration. |

## Pages & Features

| Page | Route | Description |
|------|-------|-------------|
| MangaList | `/`, `/manga` | Library grid with search, sort, pagination, category filtering, hover popovers |
| MangaDetail | `/manga/{Id}` | Manga metadata, tags, artists, chapter navigation, favorites, ratings |
| MangaReader | `/read/{MangaId}/{PageNumber}` | Full-screen reader with multiple layout modes, chapter navigation, reading progress |
| Favorites | `/favorites` | User's favorited manga organized by category |
| ReadingProgress | `/progress` | Reading history and session tracking |
| Login | `/login` | JWT authentication |
| Register | `/register` | User registration |

**Not yet migrated:** Admin pages (Dashboard, Cache, Queues, Backup, Maintenance, Chapter Groups, User Management, Configuration, Performance Dashboard). Use the classic app for admin functions.

### Reader Parity Notes (Feb 2026)

- Wheel-based page turn is supported in Blazor Web App reader via settings toggle and threshold.
- The reader now listens for wheel events from both `.reader-main` and `.click-zones-container` so overlay click-zones do not block scroll turn behavior.
- Applies across reader layouts: `Single`, `Double`, `LongStrip`, and `WideStrip`.

## How It Works

### Server Pre-Rendering (SSR)

When a user first visits `/new/manga`, the server renders the full HTML page and sends it immediately. The browser displays content in under 1 second. Meanwhile, the WASM runtime downloads in the background. Once loaded, WASM takes over interactivity (search, navigation, dialogs, etc.).

The render mode is `InteractiveAuto` — server renders first, then WASM handles subsequent interactions.

### Path Base

The app runs under the `/new/` path prefix:

- **Environment variable**: `PathBase=/new`
- **Program.cs**: `app.UsePathBase(pathBase)` strips the prefix before routing
- **App.razor**: `<base href="/new/">` ensures relative URLs resolve correctly
- **Navigation**: All `NavigateTo()` calls use relative paths (no leading `/`) so they work with any base path

### API Access

The server project includes a reverse proxy for API calls:

```
Browser --> /new/api/* --> BlazorApp server --> http://api:8080/api/*
```

This allows the WASM client to call `/api/*` relative to its origin without CORS issues. The server forwards requests including auth headers and request bodies.

### Authentication

Both apps share the same JWT tokens via `localStorage` (same origin through the gateway). Logging in on either app authenticates you on both.

- `JwtAuthenticationStateProvider` reads tokens from `localStorage`
- `JwtHandler` (DelegatingHandler) attaches Bearer tokens to API requests
- `OperatingSystem.IsBrowser()` guards prevent `localStorage` access during SSR

## Site Switcher

A swap button in the app bar lets users switch between the classic and new versions. It preserves the current URL context:

| From | To | Example |
|------|----|---------|
| `/manga?search=test` | `/new/manga?search=test` | Search state preserved |
| `/new/manga/42` | `/manga/42` | Detail page preserved |
| `/read/42/15` | `/new/read/42/15` | Reader page preserved |

The manga reader also has a dedicated switch button in the top navigation bar.

**How it works:**
- Classic app: prepends `/new` to current `PathAndQuery`
- New app: strips `/new` prefix from current `PathAndQuery`
- Both use `forceLoad: true` to trigger a full page load (required since they're separate apps)

## Running

### Docker (recommended)

```powershell
.\start-docker.ps1 -Build    # Builds and starts everything
```

Access at:
- Classic app: `http://localhost:38081/manga`
- New app: `http://localhost:38081/new/manga`
- Direct (no gateway): `http://localhost:3102/new/manga`

### Local Development

```powershell
# Terminal 1: Start the API
cd MangaReaderV3API && dotnet run

# Terminal 2: Start the Blazor Web App
cd MangaReaderV3Web.BlazorApp && dotnet run
```

The app runs on `http://localhost:5003` by default in local dev (check `launchSettings.json`).

## Docker Configuration

```yaml
# docker-compose.yml
web-blazor:
  build:
    context: .
    dockerfile: MangaReaderV3Web.BlazorApp/Dockerfile
  environment:
    - ASPNETCORE_URLS=http://+:8080
    - ASPNETCORE_ENVIRONMENT=Development
    - ApiBaseUrl=http://api:8080      # Internal API URL for reverse proxy
    - PathBase=/new                    # URL prefix
  ports:
    - "3102:8080"                      # Direct access
```

The Dockerfile uses Alpine base for minimal image size.

## Nginx Gateway

```nginx
# /new/ routes to the Blazor Web App
location /new/ {
    proxy_pass http://web_blazor_server;
    # WebSocket support for Blazor Server interactivity
    proxy_http_version 1.1;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection "upgrade";
}
```

**Important:** If the `web-blazor` container restarts, you must also restart the gateway (`docker restart mangareader-gateway`). Nginx caches upstream DNS resolution and won't pick up the new container IP automatically.

## Testing

### E2E Tests

```powershell
.\run-e2e.ps1 -Filter "SiteSwitcher"
```

The `SiteSwitcherE2ETests` class covers:
- Gateway routing (old app at `/`, new app at `/new/`)
- Site switcher navigation in both directions
- URL preservation (path + query params)
- Round-trip switching (old -> new -> old -> new)
- Internal navigation within the new app
- Shared authentication across apps

## Key Differences from Classic App

| Aspect | Classic (WASM) | New (Blazor Web App) |
|--------|----------------|---------------------|
| Initial load | 10-15s (downloads WASM runtime) | <1s (server pre-renders HTML) |
| Hosting | Static files via nginx | ASP.NET Core server |
| Navigation paths | Absolute (`/manga`) | Relative (`manga`) |
| JS interop | Always available | Guarded with `OperatingSystem.IsBrowser()` |
| Admin pages | Full admin section | Not yet migrated |
| API calls | Direct to backend via gateway | Reverse-proxied through server |
| Base path | `/` | `/new/` |

## Remaining Work

- [ ] Migrate admin pages (Dashboard, Cache, Queues, Backup, Maintenance, etc.)
- [ ] Add admin nav section to MainLayout
- [ ] Performance benchmarks (SSR vs pure WASM cold start)
- [ ] Consider streaming rendering (`[StreamRendering]`) for data-heavy pages
