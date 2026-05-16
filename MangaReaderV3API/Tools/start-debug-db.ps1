#!/usr/bin/env pwsh

# This script starts the PostgreSQL database in Docker for debugging

# Stop and remove existing containers if they exist
Write-Host "Stopping any existing containers..." -ForegroundColor Cyan
docker-compose -f docker-compose.debug.yml down

# Start the PostgreSQL container
Write-Host "Starting PostgreSQL container..." -ForegroundColor Cyan
docker-compose -f docker-compose.debug.yml up -d postgres

# Wait for PostgreSQL to be ready
Write-Host "Waiting for PostgreSQL to be ready..." -ForegroundColor Cyan
$retries = 0
$maxRetries = 30
$ready = $false

while (-not $ready -and $retries -lt $maxRetries) {
    $retries++
    Write-Host "Checking PostgreSQL readiness (attempt $retries of $maxRetries)..." -ForegroundColor Gray
    
    try {
        $result = docker exec mangareader-postgres pg_isready -U mangauser
        if ($result -like "*accepting connections*") {
            $ready = $true
            Write-Host "PostgreSQL is ready!" -ForegroundColor Green
        }
        else {
            Write-Host "PostgreSQL not ready yet, waiting..." -ForegroundColor Yellow
            Start-Sleep -Seconds 2
        }
    }
    catch {
        Write-Host "Error checking PostgreSQL readiness, waiting..." -ForegroundColor Yellow
        Start-Sleep -Seconds 2
    }
}

if (-not $ready) {
    Write-Host "PostgreSQL did not become ready in time. Please check the container logs." -ForegroundColor Red
    exit 1
}

# Apply migrations
Write-Host "Applying database migrations..." -ForegroundColor Cyan
dotnet ef database update --project MangaReaderV3API

# Start pgAdmin if requested
if ($args -contains "--pgadmin") {
    Write-Host "Starting pgAdmin container..." -ForegroundColor Cyan
    docker-compose -f docker-compose.debug.yml up -d pgadmin
    Write-Host "pgAdmin is available at http://localhost:5050" -ForegroundColor Green
    Write-Host "Login with email: admin@example.com, password: admin" -ForegroundColor Green
}

Write-Host "Database is ready for debugging!" -ForegroundColor Green
Write-Host "You can now start your application in debug mode." -ForegroundColor Green
Write-Host "Use the 'MangaReaderV3API_DockerDB' launch profile in Visual Studio." -ForegroundColor Green 