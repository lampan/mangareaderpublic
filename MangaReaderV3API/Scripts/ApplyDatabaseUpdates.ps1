#!/usr/bin/env pwsh
# Script to automate database updates and fix GIN indexes

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$apiDir = Split-Path -Parent $scriptDir

Write-Host "Starting database update process..." -ForegroundColor Cyan

# Step 1: Navigate to the API directory
Set-Location $apiDir
Write-Host "Current directory: $(Get-Location)" -ForegroundColor Gray

# Step 2: Apply the migration to update the database schema
Write-Host "Applying database migrations..." -ForegroundColor Yellow
dotnet ef database update
if ($LASTEXITCODE -ne 0) {
    Write-Host "Error applying migrations. Exiting." -ForegroundColor Red
    exit 1
}
Write-Host "Migrations applied successfully." -ForegroundColor Green

# Step 3: Execute the SQL script to fix GIN indexes
Write-Host "Executing SQL script to fix GIN indexes..." -ForegroundColor Yellow
$connectionString = (Get-Content appsettings.json | ConvertFrom-Json).ConnectionStrings.DefaultConnection

# Extract database name from connection string
$dbName = $connectionString -split ";" | Where-Object { $_ -like "*Database=*" } | ForEach-Object { ($_ -split "=")[1] }
if (-not $dbName) {
    Write-Host "Could not extract database name from connection string. Please check appsettings.json." -ForegroundColor Red
    exit 1
}

# Run the SQL script using psql
$sqlScriptPath = Join-Path $scriptDir "FixGinIndexes.sql"
Write-Host "Running SQL script: $sqlScriptPath" -ForegroundColor Gray
Write-Host "On database: $dbName" -ForegroundColor Gray

# Extract host, port, username from connection string
$dbHost = $connectionString -split ";" | Where-Object { $_ -like "*Host=*" } | ForEach-Object { ($_ -split "=")[1] }
$port = $connectionString -split ";" | Where-Object { $_ -like "*Port=*" } | ForEach-Object { ($_ -split "=")[1] }
$username = $connectionString -split ";" | Where-Object { $_ -like "*Username=*" } | ForEach-Object { ($_ -split "=")[1] }

if (-not $dbHost -or -not $port -or -not $username) {
    Write-Host "Could not extract connection details. Using default psql connection." -ForegroundColor Yellow
    psql -d $dbName -f $sqlScriptPath
} else {
    psql -h $dbHost -p $port -U $username -d $dbName -f $sqlScriptPath
}

if ($LASTEXITCODE -ne 0) {
    Write-Host "Error executing SQL script. Exiting." -ForegroundColor Red
    exit 1
}

Write-Host "SQL script executed successfully." -ForegroundColor Green
Write-Host "Database update process completed successfully!" -ForegroundColor Cyan 