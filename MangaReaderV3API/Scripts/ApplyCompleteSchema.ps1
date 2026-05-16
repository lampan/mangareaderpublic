#!/usr/bin/env pwsh
# Script to apply the complete schema to a new database

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$apiDir = Split-Path -Parent $scriptDir

Write-Host "Starting schema application process..." -ForegroundColor Cyan

# Step 1: Navigate to the API directory
Set-Location $apiDir
Write-Host "Current directory: $(Get-Location)" -ForegroundColor Gray

# Step 2: Extract database connection details from appsettings.json
Write-Host "Extracting database connection details..." -ForegroundColor Yellow
$connectionString = (Get-Content appsettings.json | ConvertFrom-Json).ConnectionStrings.DefaultConnection

# Extract database name from connection string
$dbName = $connectionString -split ";" | Where-Object { $_ -like "*Database=*" } | ForEach-Object { ($_ -split "=")[1] }
if (-not $dbName) {
    Write-Host "Could not extract database name from connection string. Please check appsettings.json." -ForegroundColor Red
    exit 1
}

# Extract host, port, username from connection string
$dbHost = $connectionString -split ";" | Where-Object { $_ -like "*Host=*" } | ForEach-Object { ($_ -split "=")[1] }
$port = $connectionString -split ";" | Where-Object { $_ -like "*Port=*" } | ForEach-Object { ($_ -split "=")[1] }
$username = $connectionString -split ";" | Where-Object { $_ -like "*Username=*" } | ForEach-Object { ($_ -split "=")[1] }
$password = $connectionString -split ";" | Where-Object { $_ -like "*Password=*" } | ForEach-Object { ($_ -split "=")[1] }

if (-not $dbHost -or -not $port -or -not $username -or -not $password) {
    Write-Host "Could not extract all connection details. Please check appsettings.json." -ForegroundColor Red
    exit 1
}

Write-Host "Database connection details:" -ForegroundColor Gray
Write-Host "  Host: $dbHost" -ForegroundColor Gray
Write-Host "  Port: $port" -ForegroundColor Gray
Write-Host "  Database: $dbName" -ForegroundColor Gray
Write-Host "  Username: $username" -ForegroundColor Gray

# Step 3: Check if psql is available
try {
    $psqlVersion = Invoke-Expression "psql --version"
    Write-Host "PostgreSQL client found: $psqlVersion" -ForegroundColor Green
} catch {
    Write-Host "PostgreSQL client (psql) not found. Please install PostgreSQL client tools." -ForegroundColor Red
    Write-Host "You can manually apply the schema using the CompleteSchema.sql file." -ForegroundColor Yellow
    exit 1
}

# Step 4: Check if the database exists
Write-Host "Checking if database exists..." -ForegroundColor Yellow
$env:PGPASSWORD = $password
$dbExists = Invoke-Expression "psql -h $dbHost -p $port -U $username -d postgres -t -c `"SELECT 1 FROM pg_database WHERE datname='$dbName'`""

if ($dbExists -match "1") {
    Write-Host "Database '$dbName' already exists." -ForegroundColor Yellow
    $confirmation = Read-Host "Do you want to drop and recreate the database? (y/n)"
    if ($confirmation -eq 'y') {
        Write-Host "Dropping database '$dbName'..." -ForegroundColor Yellow
        Invoke-Expression "psql -h $dbHost -p $port -U $username -d postgres -c `"DROP DATABASE $dbName`""
        if ($LASTEXITCODE -ne 0) {
            Write-Host "Error dropping database. Exiting." -ForegroundColor Red
            exit 1
        }
        Write-Host "Database dropped successfully." -ForegroundColor Green
    } else {
        Write-Host "Aborting. Please manually apply the schema if needed." -ForegroundColor Yellow
        exit 0
    }
}

# Step 5: Create the database
Write-Host "Creating database '$dbName'..." -ForegroundColor Yellow
Invoke-Expression "psql -h $dbHost -p $port -U $username -d postgres -c `"CREATE DATABASE $dbName`""
if ($LASTEXITCODE -ne 0) {
    Write-Host "Error creating database. Exiting." -ForegroundColor Red
    exit 1
}
Write-Host "Database created successfully." -ForegroundColor Green

# Step 6: Apply the schema
Write-Host "Applying schema to database..." -ForegroundColor Yellow
$schemaPath = Join-Path $scriptDir "CompleteSchema.sql"
Invoke-Expression "psql -h $dbHost -p $port -U $username -d $dbName -f `"$schemaPath`""
if ($LASTEXITCODE -ne 0) {
    Write-Host "Error applying schema. Exiting." -ForegroundColor Red
    exit 1
}
Write-Host "Schema applied successfully." -ForegroundColor Green

Write-Host "Schema application process completed successfully!" -ForegroundColor Cyan 