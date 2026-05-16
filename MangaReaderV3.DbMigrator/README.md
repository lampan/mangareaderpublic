# MangaReaderV3.DbMigrator

This project is a dedicated console application for managing the MangaReaderV3 database schema.

## Purpose

1.  **Standard Migrations**: Applies EF Core migrations (creating tables, columns, indexes, etc.).
2.  **Custom Indexes**: Applies custom PostgreSQL GIN (Generalized Inverted Index) indexes required for high-performance fuzzy text search.

## Why is this separate?

The main API project (`MangaReaderV3API`) previously attempted to run these migrations at startup. This caused issues in production Docker environments where:
*   Standard migrations might run, but custom index logic (which wasn't part of EF Core) was skipped if using external tools.
*   The API container required elevated database permissions or risked race conditions during startup.

By isolating this into a separate tool, we ensure:
*   **Correctness**: Both schema and indexes are *always* applied together.
*   **Separation of Concerns**: The API is stateless and assumes the DB is ready. The `migrations` container handles the setup.

## How Migrations Work

### Architecture Overview

```
┌─────────────────────────────────────────────────────────────────────┐
│                          Migration Flow                              │
├─────────────────────────────────────────────────────────────────────┤
│                                                                      │
│  1. CREATE migrations    ───►  MangaReaderV3API/                    │
│     (dotnet ef)                └── Migrations/                       │
│                                    ├── *_MigrationName.cs           │
│                                    ├── *_MigrationName.Designer.cs  │
│                                    └── AppDbContextModelSnapshot.cs │
│                                                                      │
│  2. RUN migrations       ───►  MangaReaderV3.DbMigrator/            │
│     (dotnet run)               └── Program.cs                        │
│                                    ├── context.Database.MigrateAsync │
│                                    └── FixGinIndexesAsync()          │
│                                                                      │
└─────────────────────────────────────────────────────────────────────┘
```

### Key Components

| Component | Location | Purpose |
|-----------|----------|---------|
| **DbContext** | `MangaReaderV3API/Data/Context/DbContext.cs` | Defines the database schema (entities, indexes, relationships) |
| **DesignTimeFactory** | `MangaReaderV3API/Data/Context/AppDbContextFactory.cs` | Allows EF tools to create DbContext at design time for migrations |
| **Migrations** | `MangaReaderV3API/Migrations/` | Generated migration files that describe schema changes |
| **DbMigrator** | `MangaReaderV3.DbMigrator/Program.cs` | Console app that runs migrations and custom indexes |
| **GIN Indexes** | `MangaReaderV3API/Extensions/DatabaseExtensions.cs` | Custom PostgreSQL indexes that EF Core can't generate |

## Creating a New Migration

When you modify the `DbContext` (add entities, change indexes, etc.), you need to create a migration:

### Step 1: Make Schema Changes

Edit `MangaReaderV3API/Data/Context/DbContext.cs`:

```csharp
// Example: Add a unique index
modelBuilder.Entity<Manga>()
    .HasIndex(m => m.FilePath)
    .IsUnique()
    .HasFilter("\"FilePath\" IS NOT NULL");
```

### Step 2: Generate the Migration

Run from the **MangaReaderV3API** directory (where the DbContext and DesignTimeFactory are):

```powershell
cd MangaReaderV3API
dotnet ef migrations add YourMigrationName
```

This generates:
- `Migrations/{timestamp}_YourMigrationName.cs` - The migration code
- `Migrations/{timestamp}_YourMigrationName.Designer.cs` - Model snapshot at this point
- Updates `Migrations/AppDbContextModelSnapshot.cs` - Current model state

### Step 3: Review and Edit (if needed)

Sometimes you need to add custom SQL to a migration. For example, cleaning up data before adding a unique constraint:

```csharp
protected override void Up(MigrationBuilder migrationBuilder)
{
    // Custom SQL to run BEFORE the auto-generated code
    migrationBuilder.Sql(@"
        DELETE FROM ""Mangas"" WHERE ...
    ");

    // Auto-generated code follows
    migrationBuilder.CreateIndex(...);
}
```

### Step 4: Apply the Migration

#### Docker (Recommended)
```bash
docker-compose up --build migrations
```

#### Local Development
```powershell
cd MangaReaderV3.DbMigrator
dotnet run
```

## Running Migrations

### Docker (Recommended)
The `migrations` service in `docker-compose.yml` runs automatically before the API starts:

```bash
docker-compose up --build migrations
```

### Local Development
```powershell
# Ensure your DB connection is configured via environment variables:
$env:DB_HOST = "localhost"
$env:DB_PORT = "5432"
$env:DB_NAME = "mangareader"
$env:DB_USER = "postgres"
$env:DB_PASSWORD = "postgres"

# Run the migrator
dotnet run --project MangaReaderV3.DbMigrator
```

Or use a full connection string:
```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=mangareader;Username=postgres;Password=postgres"
dotnet run --project MangaReaderV3.DbMigrator
```

## Common Commands

```powershell
# Create a new migration
cd MangaReaderV3API
dotnet ef migrations add MigrationName

# Remove the last migration (if not yet applied)
cd MangaReaderV3API
dotnet ef migrations remove

# List all migrations
cd MangaReaderV3API
dotnet ef migrations list

# Generate SQL script (for review or manual application)
cd MangaReaderV3API
dotnet ef migrations script

# Apply migrations via DbMigrator
dotnet run --project MangaReaderV3.DbMigrator
```

## Configuration

The DbMigrator reads database connection from:

1. **Environment Variable** (preferred): `ConnectionStrings__DefaultConnection`
2. **Individual Environment Variables**:
   - `DB_HOST` (default: localhost)
   - `DB_PORT` (default: 5432)
   - `DB_NAME` (default: mangareader)
   - `DB_USER` (default: postgres)
   - `DB_PASSWORD` (default: postgres)

## Troubleshooting

### "Your startup project doesn't reference Microsoft.EntityFrameworkCore.Design"
Run the `dotnet ef` commands from `MangaReaderV3API`, not `MangaReaderV3.DbMigrator`.

### Migration fails with unique constraint violation
If adding a unique constraint to a column that has duplicates:
1. Add a `migrationBuilder.Sql()` call at the start of `Up()` to clean up duplicates
2. Then the auto-generated index creation will succeed

### Pending model changes detected
If EF detects your model doesn't match the last migration:
```powershell
cd MangaReaderV3API
dotnet ef migrations add FixPendingChanges
```
