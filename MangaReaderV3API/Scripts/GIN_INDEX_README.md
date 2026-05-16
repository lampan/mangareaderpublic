# GIN Index Fix for PostgreSQL

> **Note**: This fix is now applied automatically by `MangaReaderV3.DbMigrator` on every startup (via `FixGinIndexesAsync()`). You do not need to run any of these scripts manually under normal operation. This document is kept for reference and troubleshooting only.

This document explains how GIN indexes are managed in PostgreSQL for the MangaReader application.

## Problem

PostgreSQL does not support unique constraints on GIN indexes. When using Entity Framework Core with PostgreSQL, if you try to create a GIN index with a unique constraint, you'll encounter the following error:

```
access method 'gin' does not support unique indexes
```

## Solution

We've implemented several solutions to fix this issue in different environments:

### 1. Automatic Fix During Application Startup

The application automatically fixes GIN indexes during startup by:

1. Applying any pending migrations
2. Installing the `pg_trgm` extension if not already installed
3. Creating a PostgreSQL function to fix GIN indexes
4. Executing the function to apply the fixes

This happens automatically when the application starts, so you don't need to do anything manually.

### 2. Manual Fix Using SQL Script

If you need to manually fix the indexes, you can use the `FixGinIndexes.sql` script:

```bash
# Connect to your PostgreSQL database
psql -U postgres -d mangareader -f Scripts/FixGinIndexes.sql
```

### 3. Docker Environment

For Docker environments, we've included:

1. A custom PostgreSQL Dockerfile that installs the `pg_trgm` extension
2. An initialization script that creates the fix function
3. A docker-compose configuration that sets up the environment correctly

### 4. Test Environment (TestContainers)

For test environments using TestContainers, we've provided:

1. A helper class `PostgreSqlContainerHelper` with extension methods to configure TestContainers
2. A method to fix GIN indexes in test databases

## How to Use in Different Environments

### Production/Development (API running directly)

No action needed - the application automatically fixes indexes on startup.

### Docker Environment

Run the application using docker-compose:

```bash
docker-compose up -d
```

### Test Environment

Configure your TestContainers in your test setup:

```csharp
// Configure the PostgreSQL container
var postgresContainer = new PostgreSqlBuilder()
    .ConfigureWithPgTrgm() // This adds pg_trgm extension
    .Build();

// Start the container
await postgresContainer.StartAsync();

// After creating your test database and applying migrations
await PostgreSqlContainerHelper.FixGinIndexesInTestDatabaseAsync(dbContext, logger);
```

## Technical Details

The fix works by:

1. Dropping existing GIN indexes with unique constraints
2. Creating regular B-tree indexes with unique constraints for name fields
3. Creating GIN indexes for text search without unique constraints

This approach maintains both the uniqueness constraint (via B-tree indexes) and the text search capability (via GIN indexes). 