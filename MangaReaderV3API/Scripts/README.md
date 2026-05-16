# Database Scripts

> **Note**: GIN index setup is now handled automatically by `MangaReaderV3.DbMigrator` at startup (both locally and in Docker). The scripts in this directory are legacy tools kept for reference or manual intervention in unusual situations. Under normal operation you should not need to run them — use EF Core migrations and the DbMigrator instead.

This directory contains scripts to manage database schema and indexes in PostgreSQL.

## Available Scripts

### Database Update Scripts
1. `FixGinIndexes.sql` - SQL script to fix GIN indexes by separating unique B-tree indexes from non-unique GIN indexes
2. `ApplyDatabaseUpdates.ps1` - PowerShell script to automate the database update process (Windows)
3. `ApplyDatabaseUpdates.sh` - Bash script to automate the database update process (Linux/macOS)
4. `ApplyDatabaseUpdates-Docker.sh` - Bash script for Docker environments

### Schema Generation Scripts
5. `GenerateFixedSchema.ps1` - PowerShell script to generate a complete SQL schema with proper GIN indexes (Windows)
6. `GenerateFixedSchema.sh` - Bash script to generate a complete SQL schema with proper GIN indexes (Linux/macOS)

## Prerequisites

- .NET Core SDK with Entity Framework Core tools installed
- PostgreSQL client tools (psql) installed and available in your PATH (for update scripts)
- Proper database connection configured in `appsettings.json` or environment variables (for Docker)

## How to Use

### Database Update Scripts

#### Windows (PowerShell)

```powershell
# Navigate to the Scripts directory
cd MangaReaderV3API/Scripts

# Run the PowerShell script
./ApplyDatabaseUpdates.ps1
```

#### Linux/macOS (Bash)

```bash
# Navigate to the Scripts directory
cd MangaReaderV3API/Scripts

# Make the script executable (if needed)
chmod +x ApplyDatabaseUpdates.sh

# Run the bash script
./ApplyDatabaseUpdates.sh
```

#### Docker Environment

```bash
# Navigate to the Scripts directory
cd MangaReaderV3API/Scripts

# Make the script executable (if needed)
chmod +x ApplyDatabaseUpdates-Docker.sh

# Run the Docker-specific script
./ApplyDatabaseUpdates-Docker.sh
```

For Docker environments, ensure the following environment variables are set:
- `POSTGRES_HOST` - PostgreSQL host (default: localhost)
- `POSTGRES_PORT` - PostgreSQL port (default: 5432)
- `POSTGRES_DB` - Database name (default: mangareader)
- `POSTGRES_USER` - Database user (default: postgres)
- `POSTGRES_PASSWORD` - Database password (default: postgres)

### Schema Generation Scripts

#### Windows (PowerShell)

```powershell
# Navigate to the Scripts directory
cd MangaReaderV3API/Scripts

# Run the PowerShell script
./GenerateFixedSchema.ps1
```

#### Linux/macOS (Bash)

```bash
# Navigate to the Scripts directory
cd MangaReaderV3API/Scripts

# Make the script executable (if needed)
chmod +x GenerateFixedSchema.sh

# Run the bash script
./GenerateFixedSchema.sh
```

The schema generation scripts will create:
1. `GeneratedSchema.sql` - The base schema generated from Entity Framework
2. `CompleteSchema.sql` - The complete schema with pg_trgm extension and GIN index fixes

You can use the complete schema to create a new database from scratch:

```bash
psql -U postgres -d postgres -c "CREATE DATABASE mangareader"
psql -U postgres -d mangareader -f CompleteSchema.sql
```

## What the Scripts Do

### Database Update Scripts
1. Apply any pending Entity Framework migrations to update the database schema
2. Execute the SQL script to fix GIN indexes in PostgreSQL:
   - Drop existing GIN indexes with unique constraints
   - Create regular B-tree indexes with unique constraints for name fields
   - Create GIN indexes for text search without unique constraints
   - Fix other GIN indexes to ensure they don't have unique constraints

### Schema Generation Scripts
1. Generate a SQL script from the current Entity Framework model
2. Append the GIN index fixes to the generated script
3. Create a final script that includes the pg_trgm extension at the beginning
4. The resulting script can be used to create a new database with the correct schema and indexes

## Troubleshooting

If you encounter issues with the scripts:

1. Ensure your database connection string in `appsettings.json` is correct (or environment variables for Docker)
2. Verify that you have the necessary permissions to modify the database
3. Check that PostgreSQL client tools are properly installed
4. For permission issues on Linux/macOS, ensure the script is executable with `chmod +x ApplyDatabaseUpdates.sh`

## Manual Execution

If you prefer to run the steps manually:

### For database updates:
1. Apply migrations: `dotnet ef database update`
2. Execute the SQL script: `psql -d your_database_name -f Scripts/FixGinIndexes.sql`

### For schema generation:
1. Generate the schema: `dotnet ef dbcontext script -o schema.sql`
2. Manually add the pg_trgm extension and GIN index fixes to the generated script

## CI/CD Integration

These scripts can be integrated into your CI/CD pipeline to automate database management during deployment. 