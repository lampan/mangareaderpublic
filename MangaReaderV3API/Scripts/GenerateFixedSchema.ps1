#!/usr/bin/env pwsh
# Script to generate a fixed SQL schema with proper GIN indexes

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$apiDir = Split-Path -Parent $scriptDir

Write-Host "Starting schema generation process..." -ForegroundColor Cyan

# Step 1: Navigate to the API directory
Set-Location $apiDir
Write-Host "Current directory: $(Get-Location)" -ForegroundColor Gray

# Step 2: Generate the SQL script from the current model
Write-Host "Generating SQL script from the current model..." -ForegroundColor Yellow
$outputPath = Join-Path $scriptDir "GeneratedSchema.sql"
dotnet ef dbcontext script -o $outputPath
if ($LASTEXITCODE -ne 0) {
    Write-Host "Error generating SQL script. Exiting." -ForegroundColor Red
    exit 1
}
Write-Host "SQL script generated successfully at: $outputPath" -ForegroundColor Green

# Step 3: Append the GIN index fixes to the generated script
Write-Host "Appending GIN index fixes to the generated script..." -ForegroundColor Yellow
$ginFixesPath = Join-Path $scriptDir "FixGinIndexes.sql"
$ginFixesContent = Get-Content $ginFixesPath -Raw

# Add a separator and comment
$separator = "`n`n-- ========================================================`n"
$separator += "-- GIN INDEX FIXES - APPLIED AFTER SCHEMA CREATION`n"
$separator += "-- ========================================================`n`n"

# Append the GIN fixes to the generated script
Add-Content -Path $outputPath -Value "$separator$ginFixesContent"

Write-Host "GIN index fixes appended successfully." -ForegroundColor Green

# Step 4: Create a final script that includes the pg_trgm extension at the beginning
Write-Host "Creating final schema script with pg_trgm extension..." -ForegroundColor Yellow
$finalScriptPath = Join-Path $scriptDir "CompleteSchema.sql"
$extensionCommand = "-- Enable the pg_trgm extension for text search capabilities`nCREATE EXTENSION IF NOT EXISTS pg_trgm;`n`n"
$generatedScript = Get-Content $outputPath -Raw
Set-Content -Path $finalScriptPath -Value "$extensionCommand$generatedScript"

Write-Host "Complete schema script generated successfully at: $finalScriptPath" -ForegroundColor Green
Write-Host "Schema generation process completed successfully!" -ForegroundColor Cyan 