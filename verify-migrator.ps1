
# verify-migrator.ps1
# 1. Starts Postgres (Port 5435 to avoid conflicts)
# 2. Runs MangaReaderV3.DbMigrator
# 3. Verifies GIN Index exists

Write-Host "--- STARTING VERIFICATION (ROBUST MODE) ---" -ForegroundColor Cyan

# 0. Create Temporary Override
# Simple valid YAML without complex quoting issues
$overrideContent = @"
version: '3.8'
services:
  postgres:
    ports:
      - 5435:5432
"@
Set-Content -Path "docker-compose.verify.yml" -Value $overrideContent

# 1. Start Postgres with Override
Write-Host "1. Starting clean Postgres container on Port 5435..." -ForegroundColor Yellow
docker-compose -f docker-compose.debug.yml -f docker-compose.verify.yml down -v 2>$null
docker-compose -f docker-compose.debug.yml -f docker-compose.verify.yml up -d postgres

if ($LASTEXITCODE -ne 0) {
    Write-Host "   ERROR: Docker Compose failed to start." -ForegroundColor Red
    Remove-Item "docker-compose.verify.yml"
    exit 1
}

# Wait for readiness
Write-Host "   Waiting for DB..."
$retries = 0
while ($retries -lt 30) {
    $status = docker inspect -f '{{.State.Health.Status}}' mangareader-postgres 2>$null
    if ($status -eq "healthy") { break }
    Start-Sleep -Seconds 1
    $retries++
}

if ($retries -eq 30) {
    Write-Host "   ERROR: DB Failed to start (Check 'docker logs mangareader-postgres')." -ForegroundColor Red
    docker-compose -f docker-compose.debug.yml -f docker-compose.verify.yml down -v
    Remove-Item "docker-compose.verify.yml"
    exit 1
}
Write-Host "   DB is UP on Port 5435." -ForegroundColor Green

# 2. Run Migrator
Write-Host "2. Running MangaReaderV3.DbMigrator..." -ForegroundColor Yellow
$env:DB_HOST = "localhost"
$env:DB_PORT = "5435"
$env:DB_NAME = "mangareader"
$env:DB_USER = "mangauser"
$env:DB_PASSWORD = "mangapassword"

dotnet run --project MangaReaderV3.DbMigrator/MangaReaderV3.DbMigrator.csproj
if ($LASTEXITCODE -ne 0) {
    Write-Host "   ERROR: Migrator exited with error." -ForegroundColor Red
    docker-compose -f docker-compose.debug.yml -f docker-compose.verify.yml down -v
    Remove-Item "docker-compose.verify.yml"
    exit 1
}
Write-Host "   Migrator finished successfully." -ForegroundColor Green

# 3. Verify Index
Write-Host "3. Verifying Index: IX_Mangas_Title_Trgm..." -ForegroundColor Yellow
# Use docker exec (internal port is still 5432)
$result = docker exec mangareader-postgres psql -U mangauser -d mangareader -tAc "SELECT indexname FROM pg_indexes WHERE indexname = 'IX_Mangas_Title_Trgm';"

if ($result.Trim() -eq "IX_Mangas_Title_Trgm") {
    Write-Host "   SUCCESS: Index found!" -ForegroundColor Green
    Write-Host "--- VERIFICATION PASSED ---" -ForegroundColor Green
}
else {
    Write-Host "   FAILURE: Index NOT found. Result: '$result'" -ForegroundColor Red
    Write-Host "--- VERIFICATION FAILED ---" -ForegroundColor Red
}

# Cleanup
Write-Host "4. Cleaning up..."
docker-compose -f docker-compose.debug.yml -f docker-compose.verify.yml down -v
Remove-Item "docker-compose.verify.yml"
