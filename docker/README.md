# Docker Setup for MangaReaderV3

This directory contains the nginx gateway configuration. The Docker Compose files live in the project root.

## Quick Start

1. Make sure Docker Desktop is installed and running.
2. Clone this repository.
3. Configure the `.env` file in the root directory with your manga folder path and any port overrides.
4. Create required external volumes (one-time per Docker engine):

```bash
docker volume create mangareaderv3_postgres-data
docker volume create mangareaderv3_redis-data
docker volume create mangareaderv3_rabbitmq-data
```

5. Run preflight checks and start:

```bash
powershell -ExecutionPolicy Bypass -File "scripts/docker-preflight.ps1"
docker compose up -d --build
```

## Configuration Files

- **docker-compose.yml**: Main stack (all services)
- **.env**: Port assignments, credentials, manga folder path
- **gateway/nginx.conf**: Nginx routing rules

## Services

### Core Services (always started)

| Service | Container | Default Port | Description |
|---------|-----------|--------------|-------------|
| postgres | mangareader-postgres | 5433 | PostgreSQL database |
| redis | mangareader-redis | 16379 | Redis cache |
| rabbitmq | mangareader-rabbitmq | 5673 | RabbitMQ message queue |
| api | mangareader-api | 5002 | Backend API |
| web | mangareader-web | 5101 | Frontend #1 — Classic Blazor WASM |
| web-blazor | mangareader-web-blazor | 5102 | Frontend #2 — Blazor Web App (SSR+WASM) |
| web-htmx | mangareader-web-htmx | 5103 | Frontend #3 — Razor Pages + HTMX |
| gateway | mangareader-gateway | 38081 | Nginx gateway (main access point) |

### Tools Profile (optional, start with `--profile tools`)

| Service | Container | Description |
|---------|-----------|-------------|
| pgadmin | mangareader-pgadmin | PostgreSQL admin UI |
| redisinsight | mangareader-redisinsight | Redis admin UI |

All ports are configurable in `.env`. The gateway proxies all frontends and the API:

- `http://localhost:38081/` → Classic WASM frontend
- `http://localhost:38081/new/` → Blazor Web App frontend
- `http://localhost:38081/htmx/` → HTMX frontend
- `http://localhost:38081/api/` → Backend API

## Environment Variables (`.env`)

Key variables to configure:

```
MANGA_FOLDER_HOST_PATH=./Manga       # Path to your manga files
THUMBNAILS_HOST_PATH=./Thumbnails    # Path for generated thumbnails

# Ports (defaults shown)
GATEWAY_PORT=38081
FRONTEND_PORT=5101
BLAZOR_FRONTEND_PORT=5102
HTMX_FRONTEND_PORT=5103
API_PORT=5002
POSTGRES_PORT=5433
REDIS_PORT=16379
RABBITMQ_PORT=5673

# Credentials
POSTGRES_USER=mangauser
POSTGRES_PASSWORD=changeme
POSTGRES_DB=mangareader
```

## Common Operations

```bash
# Start everything
docker compose up -d --build

# Start with admin tools
docker compose --profile tools up -d

# Stop everything
docker compose down

# View logs for a service
docker compose logs -f api

# Restart a single service
docker compose restart gateway

# Clean rebuild (keeps data volumes)
docker compose up -d --build --force-recreate
```

## Volumes

External persistent volumes (created once, survive `docker compose down`):

- `mangareaderv3_postgres-data` — PostgreSQL data
- `mangareaderv3_redis-data` — Redis data
- `mangareaderv3_rabbitmq-data` — RabbitMQ data

**Do NOT run `docker compose down -v`** unless you intend to wipe all data.

## Troubleshooting

- **Gateway 502**: If `web-blazor` restarts, also restart the gateway — nginx caches upstream DNS: `docker restart mangareader-gateway`
- **Migrations failed**: Check logs with `docker compose logs migrations`. Re-run with `docker compose up --build migrations`.
- **Data volume missing**: Run `scripts/docker-preflight.ps1` to verify volumes exist before starting.
