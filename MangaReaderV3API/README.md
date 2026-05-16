# MangaReaderV3API

The backend API for the MangaReaderV3 application, built with ASP.NET Core.

## Architecture

The API follows a layered architecture with clear separation of concerns:

- **Controllers** receive HTTP requests and return DTOs — no business logic.
- **Services** contain business logic (file scanning, metadata extraction, thumbnail generation, caching, system config).
- **Repositories** abstract all database access via EF Core; results are cached in Redis via `CacheService`.
- **Data layer** uses `AppDbContext` (extends `IdentityDbContext<User>`) with 35+ entities, manual mappers (`manga.ToDto()`), and no AutoMapper.

### Background Processing

Two systems handle async work:

- **MassTransit** (RabbitMQ in production, in-memory in tests) — event-driven job execution. Consumers handle file processing, thumbnail generation, metadata fetching, backups, and maintenance. Configured with 3 incremental retries for transient failures; permanent failures are logged and do not retry.
- **Hangfire** (PostgreSQL storage) — recurring scheduled jobs only: directory scan (5 min), stale job detection (15 min). Accessible at `/hangfire` (Admin only).

### Service Lifetimes

| Lifetime | Examples |
|----------|---------|
| Scoped | Controllers, repositories, business logic services |
| Singleton | `CacheService`, `ArchivePool`, `PerformanceMetricsService`, `SystemConfigService`, `MetadataSessionService` |
| Factory | `IDbContextFactory<AppDbContext>` — used by background jobs that need DB access outside the request scope |

## Directory Structure

- **Controllers/**: API endpoints
- **Models/**: Data models and DTOs
- **Services/**: Business logic and services
- **Data/**: Database context and configurations
- **Migrations/**: Entity Framework Core migrations
- **Middleware/**: Custom middleware components
- **Extensions/**: Extension methods
- **Filters/**: Action filters
- **Helpers/**: Helper classes and utilities
- **Utils/**: Utility functions
- **Exceptions/**: Custom exception classes
- **Infrastructure/**: Infrastructure components
- **Tools/**: Utility scripts and tools

## API Endpoints

The API provides several controller groups:

- **Manga**: Browse, search, and retrieve manga metadata and pages
- **Category**: Manage manga categories with timestamp tracking
- **Auth**: User registration, login, and token management
- **MangaManagement**: Administrative tools for file and directory processing
- **ReadingProgress**: Track per-user reading position, completion, and history
- **ChapterGroup**: Manage chapter groups and link related manga together
- **MangaSource**: Track metadata sync status per external source (AniList, MangaDex, etc.)
- **Favorites**: Manage user favorite lists and categories
- **UserManagement**: Admin user management with roles, lock/unlock, soft-delete
- **Maintenance**: System health monitoring, orphan cleanup, category repair, thumbnail repair
- **SystemConfig**: Runtime system configuration with audit trail (Admin only)

### System Configuration Endpoints (Admin only)

```
GET    /api/systemconfig                     # All configs (grouped by category)
GET    /api/systemconfig/category/{category} # Configs by category
PUT    /api/systemconfig                     # Update single config
PUT    /api/systemconfig/batch               # Batch update multiple configs
POST   /api/systemconfig/reset/{key}         # Reset to default value
GET    /api/systemconfig/{key}/history       # Audit trail for a setting
```

### Maintenance Endpoints (Admin only)

```
GET    /api/maintenance/summary               # System health summary (issue counts)
GET    /api/maintenance/history               # Maintenance job history
GET    /api/maintenance/orphans               # Preview orphaned manga records
GET    /api/maintenance/empty-categories      # List empty categories
GET    /api/maintenance/broken-categories     # Categories with invalid parents
GET    /api/maintenance/missing-thumbnails    # Manga without thumbnails
POST   /api/maintenance/health-check          # Trigger comprehensive health scan
POST   /api/maintenance/cleanup-orphans       # Remove orphaned records from DB
POST   /api/maintenance/repair-categories     # Fix category issues
POST   /api/maintenance/repair-thumbnails     # Queue thumbnail regeneration
POST   /api/maintenance/queue-action          # Queue individual repair action
DELETE /api/maintenance/manga/bulk            # Bulk delete manga
DELETE /api/maintenance/categories/bulk       # Bulk delete categories
GET    /api/maintenance/job-status/{jobType}  # Check pending job status
```

### Reading Progress Endpoints

```
GET    /api/user/reading-progress              # Get all progress for current user
GET    /api/user/reading-progress/{mangaId}    # Get progress for specific manga
PUT    /api/user/reading-progress/{mangaId}    # Update reading progress
POST   /api/user/reading-progress/{mangaId}/complete  # Mark as completed
GET    /api/user/reading-history               # Get reading session history
```

### Chapter Group Endpoints

```
GET    /api/chapters/groups                    # List all chapter groups
POST   /api/chapters/groups                    # Create a new chapter group
PUT    /api/chapters/groups/{id}               # Update chapter group
DELETE /api/chapters/groups/{id}               # Delete chapter group
POST   /api/chapters/groups/{id}/link          # Link manga to group
DELETE /api/chapters/groups/{id}/link/{mangaId}  # Unlink manga from group
GET    /api/chapters/manga/{mangaId}           # Get chapter group for manga
```

### Manga Source Endpoints

```
GET    /api/manga/{id}/sources                 # Get all metadata sources for manga
POST   /api/manga/{id}/sources                 # Add a metadata source
PUT    /api/manga/{id}/sources/{sourceId}      # Update source sync status
```

### User Management Endpoints (Admin only)

```
GET    /api/admin/users                        # List users (paginated, searchable)
GET    /api/admin/users/{id}                   # Get user details with activity
PUT    /api/admin/users/{id}/roles             # Update user roles
POST   /api/admin/users/{id}/lock              # Lock user account
POST   /api/admin/users/{id}/unlock            # Unlock user account
DELETE /api/admin/users/{id}?permanent=false   # Soft delete (default) or hard delete
POST   /api/admin/users/{id}/restore           # Restore soft-deleted user
GET    /api/admin/users/roles                  # Get available roles
```

## Background Jobs

The API utilizes a hybrid background processing approach:

- **Hangfire**: Used as a **scheduler** for recurring tasks (Cron jobs):
  - **Directory Scanning**: Triggered periodically based on configuration.
  - **Maintenance**: Weekly health check, daily orphan check, stale job detection.
  - **Dashboard**: Accessible at `/hangfire` (requires administrator role).

- **MassTransit**: Handles the actual **execution** of background tasks via message queues (RabbitMQ or In-Memory):
  - **File Processing**: Thumbnail generation, archive extraction.
  - **Directory Scanning**: The actual scan logic is performed by consumers.
  - **Backup & Restore**: System backup operations.
  - **Maintenance Jobs**: Health checks, orphan cleanup, category repair via dedicated consumers.
  - **Retry Policy**: 3 incremental retries with exception filtering (transient vs permanent failures).
  - **Stale Job Detection**: Hangfire job marks stuck "Running" jobs as stale every 15 minutes.

## API Documentation

The API is documented using NSwag, which provides:

- Interactive API documentation
- API testing interface
- OpenAPI specification for client generation

### Accessing the Documentation

- **Swagger UI**: `/api-docs`
- **ReDoc UI**: `/api-docs/redoc`
- **OpenAPI JSON**: `/api-docs/v1/swagger.json`

### TypeScript Client Generation

The API provides instructions for generating a TypeScript client for consuming the API from TypeScript/JavaScript applications.

To generate a TypeScript client:

1. Start the API
2. Navigate to `/api/TypeScriptClient/instructions` to view detailed instructions
3. Generate the client using NSwag Studio or OpenAPI Generator
4. Place the generated file in the `wwwroot/ts-client` directory
5. Download the client from `/api/TypeScriptClient/download`

## Database

The application uses PostgreSQL as its database. The connection string is configured in `appsettings.json`:

```json
"ConnectionStrings": {
  "DefaultConnection": "Host=mangareader-postgres;Port=5432;Database=mangareader;Username=mangauser;Password=mangapassword"
}
```

**Note:** When running in Docker, these settings are overridden by environment variables defined in `docker-compose.yml` and `.env`.

For development, the connection string in `appsettings.Development.json` points to a local PostgreSQL instance:

```json
"ConnectionStrings": {
  "DefaultConnection": "Host=localhost;Port=5432;Database=mangareader;Username=mangauser;Password=mangapassword"
}
```

## Manga Directory Watcher

The application includes a directory watcher service that monitors manga directories for changes. Configuration in `appsettings.json`:

```json
"MangaDirectoryWatcher": {
  "Directories": [],
  "ScanIntervalMinutes": 60,
  "ScanOnStartup": true,
  "SupportedExtensions": [
    ".zip",
    ".cbz",
    ".rar",
    ".cbr",
    ".pdf"
  ]
}
```

In development mode, the watcher is configured to scan more frequently and points to a local directory:

```json
"MangaDirectoryWatcher": {
  "Directories": [
    "<absolute-path-to-your-manga-folder>"
  ],
  "ScanIntervalMinutes": 5,
  "ScanOnStartup": true
}
```

## File Processing

The application processes manga files and generates thumbnails. Configuration:

```json
"FileProcessingService": {
  "MangaFolderDirectory": "C:\\MangaReader\\Manga",
  "ThumbnailDirectory": "C:\\MangaReader\\Thumbnails"
}
```

## Authentication

The API uses **ASP.NET Core Identity** with **JWT (JSON Web Token)** for authentication:

1. **Login**: `POST /api/Auth/login` with credentials returns a JWT.
2. **Authorize**: Include the token in the `Authorization` header as `Bearer <token>`.
3. **Roles**: Access to management and dashboard endpoints requires the `Administrator` role.

An initial admin user is automatically created during the first database migration/startup.

## Configuration

Configuration is managed through:

- `appsettings.json`: Production settings
- `appsettings.Development.json`: Development settings

Key configuration sections:

- `ConnectionStrings`: Database connection
- `MangaDirectoryWatcher`: Manga file scanning settings
- `FileProcessingService`: File processing paths
- `TimedMangaFileWatcherSettings`: File watcher settings
- `Logging`: Logging configuration

## Development

### Prerequisites

- .NET 9.0 SDK
- PostgreSQL database

### Running Locally

```bash
dotnet run
```

### Docker

The API can be containerized using the provided Dockerfile:

```bash
docker build -t mangareaderv3-api .
docker run -p 8080:80 mangareaderv3-api
```

## Database Migrations

The application automatically applies migrations at startup in development mode. This behavior can be controlled with the following settings:

```json
"Database": {
  "ApplyMigrationsAtStartup": true
},
"AppSettings": {
  "DisableAutoMigration": false
}
```
