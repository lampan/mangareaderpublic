# Check if Docker is running
$dockerInfo = docker info 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Host "Error: Docker is not running or not installed." -ForegroundColor Red
    Write-Host "Please start Docker Desktop and try again."
    exit 1
}

# Define required directories
$currentDir = Get-Location
$mangaDir = Join-Path $currentDir "Manga"
$thumbnailsDir = Join-Path $currentDir "Thumbnails"

# Create directories if they don't exist
if (-not (Test-Path $mangaDir)) {
    Write-Host "Creating Manga directory at $mangaDir..."
    New-Item -ItemType Directory -Force -Path $mangaDir | Out-Null
}

if (-not (Test-Path $thumbnailsDir)) {
    Write-Host "Creating Thumbnails directory at $thumbnailsDir..."
    New-Item -ItemType Directory -Force -Path $thumbnailsDir | Out-Null
}

Write-Host "Starting MangaReaderV3 (V1 Release)..." -ForegroundColor Green
Write-Host "This typically takes a few minutes on the first run to build containers."

# Run docker-compose
docker-compose -f docker-compose.prod.yml up -d --build

if ($LASTEXITCODE -eq 0) {
    Write-Host "`nSuccessfully started!" -ForegroundColor Green
    Write-Host "Access the application at: http://localhost:8081" -ForegroundColor Cyan
    Write-Host "Default Admin: admin@example.com / admin (if seeded)" 
    Write-Host "Place your manga files (.zip, .cbz) in the 'Manga' folder."
} else {
    Write-Host "`nFailed to start containers." -ForegroundColor Red
}
