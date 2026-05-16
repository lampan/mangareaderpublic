# Database Migrations in Docker

This document describes how database migrations are handled in the Docker environment for MangaReaderV3.

## Overview

The application uses **Entity Framework Core** for database migrations. However, because of the requirement for **PostgreSQL GIN Indexes** (for fuzzy text search), standard EF migrations are insufficient on their own.

We use a dedicated tool **`MangaReaderV3.DbMigrator`** to handle this process.

## The Strategy: Dedicated Migrator Container

In the `docker-compose.yml` file, there is a dedicated service named `migrations`.

### How it works:
1.  **Starts First**: The `migrations` service starts before the `api` service.
2.  **Waits**: It waits for the `postgres` database container to be healthy.
3.  **Runs Tool**: It executes the `MangaReaderV3.DbMigrator` console application.
    - **Step 1**: Applies standard EF Core migrations (`dotnet ef database update`).
    - **Step 2**: Applies custom GIN indexes (`FixGinIndexesAsync`).
4.  **Completes**: The container exits with code 0.
5.  **API Starts**: The `api` service (configured with `condition: service_completed_successfully`) starts only after migrations are done.

### Why this approach?
*   **Performance**: The API does not need to check/migrate the DB on every startup.
*   **Correctness**: It guarantees that *both* the schema and the GIN indexes are present. Standard `dotnet ef` CLI tools miss the GIN index step.
*   **Security**: The API container doesn't strictly need DDL permissions (though currently it shares credentials).

## Development vs. Production

### Production (Docker Compose)
*   **Auto-Migration**: Handled by the `migrations` container.
*   **API Configuration**: `Database__ApplyMigrationsAtStartup=false`.

### Local Development (Visual Studio)
*   **Auto-Migration**: Handled by `DatabaseInitializer.cs` inside the API.
*   **API Configuration**: `Database__ApplyMigrationsAtStartup=true` (Default).
*   **Note**: The local initializer has been updated to *also* call `FixGinIndexesAsync`, ensuring you have search indexes locally too.

## Troubleshooting

If the `migrations` container fails:
1.  Check the logs: `docker logs mangareader-migrations`
2.  Ensure DB credentials are correct in `docker-compose.yml`.
3.  Ensure the `postgres` volume isn't corrupted.

If search is slow or broken (e.g. "relation does not exist" errors for indexes):
*   You likely have a DB created by an older version of the migration script.
*   Run the migrator manually or restart the migrations service: `docker-compose up --build migrations`