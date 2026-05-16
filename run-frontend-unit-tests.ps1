$ErrorActionPreference = "Stop"

Write-Host "Running Frontend Unit Tests..." -ForegroundColor Cyan

# Define path to the test project
$TestProject = Join-Path $PSScriptRoot "MangaReaderV3Web.UnitTests"

# Build and Run Tests
try {
    dotnet test $TestProject --logger "console;verbosity=normal"
    if ($LASTEXITCODE -eq 0) {
        Write-Host "Frontend Unit Tests Passed!" -ForegroundColor Green
    } else {
        Write-Host "Frontend Unit Tests Failed!" -ForegroundColor Red
        exit 1
    }
} catch {
    Write-Host "Error running tests: $_" -ForegroundColor Red
    exit 1
}
