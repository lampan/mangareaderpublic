#!/usr/bin/env pwsh
[CmdletBinding()]
param(
    [string]$ContainerName = "mangareader-postgres",
    [string]$Database = "mangareader",
    [string]$Username = "mangauser",
    [string]$OutputDir = ".\Backups"
)

$ErrorActionPreference = "Stop"

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw "Docker CLI is not available in PATH."
}

docker inspect $ContainerName *> $null
if ($LASTEXITCODE -ne 0) {
    throw "Container '$ContainerName' was not found."
}

$isRunning = (docker inspect -f '{{.State.Running}}' $ContainerName).Trim()
if ($isRunning -ne "true") {
    throw "Container '$ContainerName' is not running."
}

if (-not (Test-Path $OutputDir)) {
    New-Item -Path $OutputDir -ItemType Directory -Force | Out-Null
}

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$fileName = "postgres-$Database-$timestamp.dump"
$hostPath = Join-Path $OutputDir $fileName
$containerPath = "/tmp/$fileName"

Write-Host "Creating backup from container '$ContainerName'..."
docker exec $ContainerName sh -c "pg_dump -U $Username -d $Database --format=custom --no-owner --no-privileges -f $containerPath"
if ($LASTEXITCODE -ne 0) {
    throw "pg_dump failed for database '$Database'."
}

docker cp "${ContainerName}:${containerPath}" "$hostPath"
if ($LASTEXITCODE -ne 0) {
    throw "Failed to copy backup file from container."
}

docker exec $ContainerName rm -f $containerPath *> $null

$backup = Get-Item $hostPath
if ($backup.Length -le 0) {
    throw "Backup file was created but is empty: $hostPath"
}

Write-Host "Backup created: $($backup.FullName)"
Write-Host "Size: $([Math]::Round($backup.Length / 1MB, 2)) MB"
