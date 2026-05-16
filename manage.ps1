#!/usr/bin/env pwsh
<#
.SYNOPSIS
    MangaReaderV3 control plane CLI.

.DESCRIPTION
    Single-script frontend for managing the stack: lifecycle (start/stop/restart),
    observability (status/logs), configuration (.env read/write), API access
    (login + GET/POST), and tests. Run without args for an interactive prompt.

.EXAMPLE
    .\manage.ps1 start
    .\manage.ps1 status
    .\manage.ps1 config set ADMIN_PASSWORD newpass123
    .\manage.ps1 api login admin@example.com SecurePassword123!
    .\manage.ps1 api get /api/Manga
    .\manage.ps1                                         # interactive prompt
#>

[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Command,

    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Rest
)

$ErrorActionPreference = "Stop"
$script:RepoRoot = $PSScriptRoot
$script:EnvFile = Join-Path $script:RepoRoot ".env"
$script:EnvExampleFile = Join-Path $script:RepoRoot ".env.example"
$script:SessionFile = Join-Path $script:RepoRoot ".manage-session"
$script:ComposeFile = Join-Path $script:RepoRoot "docker-compose.yml"

# Output helpers (ASCII-only to avoid encoding pitfalls)
function Write-Info($msg)  { Write-Host "[*] $msg" -ForegroundColor Cyan }
function Write-Ok($msg)    { Write-Host "[OK] $msg" -ForegroundColor Green }
function Write-Note($msg)  { Write-Host "[!] $msg" -ForegroundColor Yellow }
function Write-Err($msg)   { Write-Host "[X] $msg" -ForegroundColor Red }

# .env handling
function Get-EnvHashtable {
    if (-not (Test-Path $script:EnvFile)) { return @{} }
    $result = @{}
    Get-Content $script:EnvFile | ForEach-Object {
        if ($_ -match '^\s*([^#=][^=]*)=(.*)$') {
            $result[$matches[1].Trim()] = $matches[2].Trim()
        }
    }
    return $result
}

function Load-EnvIntoProcess {
    foreach ($entry in (Get-EnvHashtable).GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, "Process")
    }
}

function Set-EnvValue([string]$Key, [string]$Value) {
    if (-not (Test-Path $script:EnvFile)) {
        throw "No .env file found. Run 'manage.ps1 start' once to bootstrap from .env.example, or copy it manually."
    }
    $lines = Get-Content $script:EnvFile
    $found = $false
    $output = foreach ($line in $lines) {
        if ($line -match "^\s*$Key\s*=") {
            $found = $true
            "$Key=$Value"
        } else {
            $line
        }
    }
    if (-not $found) { $output += "$Key=$Value" }
    $output | Set-Content $script:EnvFile -Encoding UTF8
    Write-Ok "Set $Key in .env"
}

function Get-EnvValue([string]$Key) {
    return (Get-EnvHashtable)[$Key]
}

# Docker helpers
function Invoke-Compose {
    param([Parameter(ValueFromRemainingArguments)] [string[]]$ComposeArgs)
    & docker compose -f $script:ComposeFile @ComposeArgs
}

# API helpers
function Get-ApiBaseUrl {
    $port = (Get-EnvValue "API_PORT")
    if ([string]::IsNullOrWhiteSpace($port)) { $port = "5002" }
    return "http://localhost:${port}"
}

function Save-Session([pscustomobject]$Session) {
    $Session | ConvertTo-Json -Depth 5 | Set-Content $script:SessionFile -Encoding UTF8
}

function Get-Session {
    if (-not (Test-Path $script:SessionFile)) { return $null }
    return Get-Content $script:SessionFile -Raw | ConvertFrom-Json
}

function Clear-Session {
    if (Test-Path $script:SessionFile) { Remove-Item $script:SessionFile -Force }
}

function Invoke-AuthenticatedApi {
    param(
        [string]$Method,
        [string]$Path,
        [string]$Body
    )
    $session = Get-Session
    if ($null -eq $session) {
        throw "Not logged in. Run 'manage.ps1 api login' first."
    }
    $url = (Get-ApiBaseUrl) + $Path
    $headers = @{ "Authorization" = "Bearer $($session.accessToken)" }
    $params = @{
        Uri      = $url
        Method   = $Method
        Headers  = $headers
    }
    if ($Body) {
        $params.Body = $Body
        $params.ContentType = "application/json"
    }
    return Invoke-RestMethod @params
}

# Commands
function Cmd-Start {
    param([switch]$Build, [switch]$ForceRecreate)
    Write-Info "Delegating to start-docker.ps1..."
    $startArgs = @()
    if ($Build) { $startArgs += "-Build" }
    if ($ForceRecreate) { $startArgs += "-ForceRecreate" }
    & (Join-Path $script:RepoRoot "start-docker.ps1") @startArgs
}

function Cmd-Stop {
    Write-Info "Stopping stack..."
    Load-EnvIntoProcess
    Invoke-Compose down
}

function Cmd-Restart {
    param([string]$Service)
    Load-EnvIntoProcess
    if ($Service) {
        Write-Info "Restarting service: $Service"
        Invoke-Compose up -d --force-recreate $Service
    } else {
        Write-Info "Restarting full stack..."
        Invoke-Compose up -d --force-recreate
    }
}

function Cmd-Status {
    Load-EnvIntoProcess
    Write-Info "Containers:"
    Invoke-Compose ps
    Write-Host ""
    try {
        $base = Get-ApiBaseUrl
        $url = "${base}/api/Admin/system/health"
        Write-Info "API health (${url})"
        $session = Get-Session
        if ($session) {
            $health = Invoke-AuthenticatedApi -Method GET -Path "/api/Admin/system/health"
            $health | ConvertTo-Json -Depth 5 | Write-Host
        } else {
            Write-Note "Not logged in - skipping API health check. Run 'manage.ps1 api login' first."
        }
    } catch {
        Write-Err "API health check failed: $($_.Exception.Message)"
    }
}

function Cmd-Logs {
    param([string]$Service, [switch]$Follow)
    Load-EnvIntoProcess
    $logArgs = @("logs")
    if ($Follow) { $logArgs += "-f" }
    $logArgs += @("--tail", "200")
    if ($Service) { $logArgs += $Service }
    Invoke-Compose @logArgs
}

function Cmd-Config {
    param([string]$Action, [string]$Key, [string]$Value)
    switch ($Action) {
        "get" {
            if ($Key) {
                $val = Get-EnvValue $Key
                if ($null -eq $val) { Write-Note "$Key not set" } else { Write-Host $val }
            } else {
                Get-Content $script:EnvFile | Where-Object { $_ -and $_ -notmatch "^\s*#" }
            }
        }
        "set" {
            if (-not $Key -or $null -eq $Value) {
                Write-Err "Usage: manage.ps1 config set <key> <value>"
                return
            }
            Set-EnvValue $Key $Value
        }
        "edit" {
            $editor = if ($env:EDITOR) { $env:EDITOR } elseif ($IsWindows -or $env:OS -eq "Windows_NT") { "notepad" } else { "nano" }
            & $editor $script:EnvFile
        }
        default {
            Write-Err "Usage: manage.ps1 config <get|set|edit> [key] [value]"
        }
    }
}

function Cmd-ApiLogin {
    param([string]$Email, [string]$Password)
    if (-not $Email) { $Email = Read-Host "Email" }
    if (-not $Password) {
        $secure = Read-Host "Password" -AsSecureString
        $Password = [System.Net.NetworkCredential]::new("", $secure).Password
    }
    $url = (Get-ApiBaseUrl) + "/api/Auth/login"
    $body = @{ email = $Email; password = $Password } | ConvertTo-Json
    try {
        $response = Invoke-RestMethod -Uri $url -Method POST -Body $body -ContentType "application/json"
        Save-Session ([pscustomobject]@{
            accessToken  = $response.accessToken
            refreshToken = $response.refreshToken
            email        = $Email
            obtainedAt   = (Get-Date).ToString("o")
        })
        Write-Ok "Logged in as $Email. Token saved to .manage-session."
    } catch {
        Write-Err "Login failed: $($_.Exception.Message)"
    }
}

function Cmd-ApiLogout { Clear-Session; Write-Ok "Session cleared." }

function Cmd-ApiHealth {
    try {
        Invoke-AuthenticatedApi -Method GET -Path "/api/Admin/system/health" | ConvertTo-Json -Depth 5
    } catch {
        Write-Err "$($_.Exception.Message)"
    }
}

function Cmd-ApiGet {
    param([string]$Path)
    if (-not $Path) { Write-Err "Usage: manage.ps1 api get <path>"; return }
    try {
        Invoke-AuthenticatedApi -Method GET -Path $Path | ConvertTo-Json -Depth 5
    } catch {
        Write-Err "$($_.Exception.Message)"
    }
}

function Cmd-ApiPost {
    param([string]$Path, [string]$JsonBody)
    if (-not $Path) { Write-Err "Usage: manage.ps1 api post <path> [json]"; return }
    try {
        Invoke-AuthenticatedApi -Method POST -Path $Path -Body $JsonBody | ConvertTo-Json -Depth 5
    } catch {
        Write-Err "$($_.Exception.Message)"
    }
}

function Cmd-Test {
    param([string]$Target, [string]$Filter)
    switch ($Target) {
        "frontend" {
            Write-Info "Running 3 frontend test projects..."
            dotnet test (Join-Path $script:RepoRoot "MangaReaderV3Web.UnitTests/MangaReaderV3Web.UnitTests.csproj") --nologo
            dotnet test (Join-Path $script:RepoRoot "MangaReaderV3Web.BlazorApp.Tests/MangaReaderV3Web.BlazorApp.Tests.csproj") --nologo
            dotnet test (Join-Path $script:RepoRoot "MangaReaderV3Web.Htmx.Tests/MangaReaderV3Web.Htmx.Tests.csproj") --nologo
        }
        "e2e" {
            & (Join-Path $script:RepoRoot "run-e2e.ps1")
        }
        default {
            $testScript = Join-Path $script:RepoRoot "Test/run-tests.ps1"
            $extra = @()
            if ($Filter) { $extra += "-Filter"; $extra += $Filter }
            & $testScript @extra
        }
    }
}

function Cmd-Shell {
    param([string]$Service)
    if (-not $Service) {
        Write-Err "Usage: manage.ps1 shell <service>  (api | postgres | redis | rabbitmq | web | web-blazor | web-htmx)"
        return
    }
    Load-EnvIntoProcess
    $container = "mangareader-${Service}"
    Write-Info "Opening shell in ${container}..."
    docker exec -it $container sh
}

function Cmd-Clean {
    Load-EnvIntoProcess
    Write-Note "This will stop the stack and remove the api-data volume (auto-generated JWT secret will be regenerated next start)."
    $confirm = Read-Host "Continue? (y/N)"
    if ($confirm -ne "y" -and $confirm -ne "Y") { Write-Info "Aborted."; return }
    Invoke-Compose down
    docker volume rm mangareaderv3_api-data 2>$null
    Write-Ok "Cleaned. Run 'start' to bring the stack back up."
}

function Show-Help {
@"
MangaReaderV3 management CLI

Usage:
  manage.ps1                        Interactive prompt
  manage.ps1 <command> [args]       One-shot command

Lifecycle:
  start [-Build] [-ForceRecreate]   Start the stack (bootstraps .env if missing)
  stop                              docker compose down
  restart [service]                 Recreate one or all services
  status                            Container ps + API health (requires login)
  logs [service] [-Follow]          Last 200 lines (or stream with -Follow)
  clean                             Stop stack + drop api-data volume

Config:
  config get [key]                  Print one value, or the whole .env
  config set <key> <value>          Update a value in place
  config edit                       Open .env in `$EDITOR (or notepad/nano)

API:
  api login [email] [password]      Get JWT, cache in .manage-session
  api logout                        Clear cached session
  api health                        GET /api/Admin/system/health
  api get <path>                    Authenticated GET
  api post <path> [json-body]       Authenticated POST

Testing:
  test [-Filter <pattern>]          Backend xUnit (via Test/run-tests.ps1)
  test frontend                     The 3 frontend test projects
  test e2e                          Playwright (via run-e2e.ps1)

Misc:
  shell <service>                   docker exec -it into a container
  help                              Show this message
"@ | Write-Host
}

# Dispatch
function Invoke-DispatchedCommand {
    param([string]$Cmd, [string[]]$RestArgs)
    if (-not $RestArgs) { $RestArgs = @() }
    switch ($Cmd) {
        ""        { Show-Help; return }
        "help"    { Show-Help; return }
        "--help"  { Show-Help; return }
        "-h"      { Show-Help; return }

        "start"   {
            $build  = $RestArgs -contains "-Build"
            $force  = $RestArgs -contains "-ForceRecreate"
            Cmd-Start -Build:$build -ForceRecreate:$force
        }
        "stop"    { Cmd-Stop }
        "restart" { Cmd-Restart -Service $RestArgs[0] }
        "status"  { Cmd-Status }
        "logs"    {
            $svc = $RestArgs | Where-Object { $_ -notmatch "^-" } | Select-Object -First 1
            $follow = ($RestArgs -contains "-Follow") -or ($RestArgs -contains "-f")
            Cmd-Logs -Service $svc -Follow:$follow
        }
        "clean"   { Cmd-Clean }

        "config"  {
            $val = if ($RestArgs.Length -gt 2) { ($RestArgs[2..($RestArgs.Length - 1)] -join " ") } else { $null }
            Cmd-Config -Action $RestArgs[0] -Key $RestArgs[1] -Value $val
        }

        "api"     {
            switch ($RestArgs[0]) {
                "login"  { Cmd-ApiLogin -Email $RestArgs[1] -Password $RestArgs[2] }
                "logout" { Cmd-ApiLogout }
                "health" { Cmd-ApiHealth }
                "get"    { Cmd-ApiGet -Path $RestArgs[1] }
                "post"   { Cmd-ApiPost -Path $RestArgs[1] -JsonBody $RestArgs[2] }
                default  { Write-Err "Unknown api subcommand: $($RestArgs[0])"; Show-Help }
            }
        }

        "test"    {
            $target = $RestArgs[0]
            $filter = $null
            for ($i = 0; $i -lt $RestArgs.Length; $i++) {
                if ($RestArgs[$i] -eq "-Filter") { $filter = $RestArgs[$i + 1]; $i++ }
            }
            if ($target -in @("frontend", "e2e")) {
                Cmd-Test -Target $target
            } else {
                Cmd-Test -Filter $filter
            }
        }

        "shell"   { Cmd-Shell -Service $RestArgs[0] }

        default   { Write-Err "Unknown command: $Cmd"; Show-Help }
    }
}

function Start-InteractivePrompt {
    Write-Host ""
    Write-Host "MangaReaderV3 management console. Type 'help' for commands, 'exit' to quit." -ForegroundColor Cyan
    Write-Host ""
    while ($true) {
        $line = Read-Host "manga"
        if (-not $line) { continue }
        $trimmed = $line.Trim()
        if ($trimmed -in @("exit", "quit", "q")) { break }
        $parts = $trimmed -split '\s+'
        try {
            $cmd = $parts[0]
            $rest = if ($parts.Length -gt 1) { $parts[1..($parts.Length - 1)] } else { @() }
            Invoke-DispatchedCommand -Cmd $cmd -RestArgs $rest
        } catch {
            Write-Err $_.Exception.Message
        }
        Write-Host ""
    }
}

# Entry point
if ([string]::IsNullOrWhiteSpace($Command)) {
    Start-InteractivePrompt
} else {
    Invoke-DispatchedCommand -Cmd $Command -RestArgs $Rest
}
