#!/usr/bin/env pwsh
[CmdletBinding()]
param (
    [Parameter()]
    [ValidateSet("dev", "prod", "debug")]
    [string]$Environment = "dev",
    
    [Parameter()]
    [switch]$Build,
    
    [Parameter()]
    [switch]$Down,

    [Parameter()]
    [switch]$ForceRecreate,

    [Parameter()]
    [switch]$Init
)

$ErrorActionPreference = "Stop"

function Test-DockerVolume([string]$Name) {
    docker volume inspect $Name *> $null
    return ($LASTEXITCODE -eq 0)
}

function Ensure-RequiredVolumes([string[]]$Names) {
    foreach ($name in $Names) {
        if (-not (Test-DockerVolume -Name $name)) {
            Write-Host "Creating missing volume: $name"
            docker volume create $name | Out-Null
            if ($LASTEXITCODE -ne 0) {
                throw "Failed to create required Docker volume '$name'."
            }
        }
    }
}

# Bootstrap .env on first run by copying .env.example if it exists
if (-not (Test-Path .env)) {
    if (Test-Path .env.example) {
        Write-Host "No .env found. Copying .env.example to .env..."
        Copy-Item .env.example .env
        Write-Host ".env created. Review it and adjust credentials before exposing the app to the network."
    }
    else {
        throw "Missing .env and .env.example. At least one is required to start the stack."
    }
}

# Set environment variables from .env file
Get-Content .env | ForEach-Object {
    if ($_ -match "^\s*([^#][^=]+)=(.*)$") {
        $key = $matches[1].Trim()
        $value = $matches[2].Trim()
        [Environment]::SetEnvironmentVariable($key, $value, "Process")
    }
}

# Auto-create manga / thumbnail folders so the bind mounts don't bind to nothing
$mangaPath = $env:MANGA_FOLDER_HOST_PATH
if ($mangaPath -and -not (Test-Path $mangaPath)) {
    Write-Host "Creating manga folder: $mangaPath"
    New-Item -ItemType Directory -Force -Path $mangaPath | Out-Null
}
$thumbPath = $env:THUMBNAIL_HOST_PATH
if ($thumbPath -and -not (Test-Path $thumbPath)) {
    Write-Host "Creating thumbnails folder: $thumbPath"
    New-Item -ItemType Directory -Force -Path $thumbPath | Out-Null
}
$externalPath = $env:EXTERNAL_MANGA_HOST_PATH
if ($externalPath -and -not (Test-Path $externalPath)) {
    Write-Host "Creating optional external library folder: $externalPath"
    New-Item -ItemType Directory -Force -Path $externalPath | Out-Null
}

# Define Docker Compose command based on environment
$composeFiles = @("-f", "docker-compose.yml")
switch ($Environment) {
    "prod" {
        $composeFiles += @("-f", "docker-compose.prod.yml")
        Write-Host "Using production configuration"
    }
    "debug" {
        $composeFiles = @("-f", "docker-compose.debug.yml")
        Write-Host "Using debug configuration"
    }
    default {
        # For dev, use the default override
        if (Test-Path "docker-compose.override.yml") {
            $composeFiles += @("-f", "docker-compose.override.yml")
            Write-Host "Using development configuration with override"
        }
        else {
            Write-Host "Using development configuration"
        }
    }
}

# Determine the action to take
if ($Down) {
    Write-Host "Stopping containers..."
    docker compose @composeFiles down
}
else {
    $requiredVolumes = @(
        "mangareaderv3_postgres-data",
        "mangareaderv3_redis-data",
        "mangareaderv3_rabbitmq-data"
    )

    # Auto-create any missing pinned volumes on first run.
    Write-Host "Ensuring required Docker volumes exist..."
    Ensure-RequiredVolumes -Names $requiredVolumes

    if (Test-Path ".\scripts\docker-preflight.ps1") {
        Write-Host "Running Docker preflight checks..."
        & ".\scripts\docker-preflight.ps1"
        if ($LASTEXITCODE -ne 0) {
            Write-Host "Docker preflight failed after volume init. Startup aborted."
            exit 1
        }
    }

    $upArgs = @("up", "-d")
    if ($Build) { $upArgs += "--build" }
    if ($ForceRecreate) { $upArgs += "--force-recreate" }
    
    Write-Host "Starting containers..."
    docker compose @composeFiles @upArgs
    
    # Display container status
    docker compose @composeFiles ps
    
    # Display access URLs
    $gatewayPort  = if ($env:GATEWAY_PORT)         { $env:GATEWAY_PORT.Trim() }         else { "38081" }
    $frontendPort = if ($env:FRONTEND_PORT)        { $env:FRONTEND_PORT.Trim() }        else { "5101" }
    $blazorPort   = if ($env:BLAZOR_FRONTEND_PORT) { $env:BLAZOR_FRONTEND_PORT.Trim() } else { "5102" }
    $htmxPort     = if ($env:HTMX_FRONTEND_PORT)   { $env:HTMX_FRONTEND_PORT.Trim() }   else { "5103" }
    $apiPort      = if ($env:API_PORT)             { $env:API_PORT.Trim() }             else { "5002" }

    Write-Host "`nAccess the application at:"
    Write-Host "  Gateway (start here):  http://localhost:$gatewayPort"
    Write-Host "  Blazor WASM frontend:  http://localhost:$frontendPort"
    Write-Host "  Blazor Web App:        http://localhost:$blazorPort/new/"
    Write-Host "  HTMX frontend:         http://localhost:$htmxPort/htmx/"
    Write-Host "  API + Swagger docs:    http://localhost:$apiPort/api-docs"
    Write-Host ""
    Write-Host "Default login: admin@example.com / SecurePassword123!  (change in .env)"
} 
