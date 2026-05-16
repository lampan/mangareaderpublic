#!/usr/bin/env pwsh
[CmdletBinding()]
param(
    [string[]]$RequiredVolumes = @(
        "mangareaderv3_postgres-data",
        "mangareaderv3_redis-data",
        "mangareaderv3_rabbitmq-data"
    ),
    [string]$ComposeFile = "docker-compose.yml"
)

$ErrorActionPreference = "Stop"

function Assert-Command([string]$CommandName) {
    if (-not (Get-Command $CommandName -ErrorAction SilentlyContinue)) {
        throw "Required command '$CommandName' was not found in PATH."
    }
}

function Assert-DockerDaemon {
    docker info *> $null
    if ($LASTEXITCODE -ne 0) {
        throw "Docker daemon is not reachable. Start Docker Desktop and retry."
    }
}

function Get-CurrentDockerContext {
    $ctx = docker context show
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($ctx)) {
        throw "Failed to resolve Docker context."
    }
    return $ctx.Trim()
}

function Test-DockerVolume([string]$Name) {
    docker volume inspect $Name *> $null
    return ($LASTEXITCODE -eq 0)
}

function Get-MissingVolumes([string[]]$Names) {
    $missing = @()
    foreach ($name in $Names) {
        if (-not (Test-DockerVolume -Name $name)) {
            $missing += $name
        }
    }
    return $missing
}

Assert-Command docker
Assert-DockerDaemon

$context = Get-CurrentDockerContext
Write-Host "Docker context: $context"

if (-not (Test-Path $ComposeFile)) {
    throw "Compose file '$ComposeFile' was not found."
}

$composeVolumes = docker compose -f $ComposeFile config --volumes 2>$null
if ($LASTEXITCODE -ne 0) {
    throw "Failed to parse compose volumes from '$ComposeFile'."
}

Write-Host "Compose volumes: $($composeVolumes -join ', ')"

$missingVolumes = Get-MissingVolumes -Names $RequiredVolumes
if ($missingVolumes.Count -gt 0) {
    Write-Error ("Missing required Docker volumes: " + ($missingVolumes -join ", "))
    Write-Host ""
    Write-Host "Create them once with:"
    foreach ($v in $missingVolumes) {
        Write-Host "  docker volume create $v"
    }
    exit 1
}

Write-Host "Preflight passed. Required volumes exist."
