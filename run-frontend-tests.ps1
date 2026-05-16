param(
    [string]$Filter = "MockTests"
)

$frontendProcess = $null
$existingProcess = $false
$url = "http://localhost:5091"

try {
    # Check if the frontend is already running
    try {
        $request = [System.Net.WebRequest]::Create($url)
        $request.Timeout = 1000
        $response = $request.GetResponse()
        $response.Close()
        $existingProcess = $true
        Write-Host "Frontend is already running at $url. Using existing instance." -ForegroundColor Green
    }
    catch {
        # Not running, will start it
        Write-Host "Frontend not detected. Starting MangaReaderV3Web..." -ForegroundColor Cyan
    }

    if (-not $existingProcess) {
        # Set BASE_URL for ReaderMockTests to pick up
        $env:BASE_URL = $url
        # Start the frontend in the background
        $startInfo = New-Object System.Diagnostics.ProcessStartInfo
        $startInfo.FileName = "dotnet"
        $startInfo.Arguments = "run"
        $startInfo.WorkingDirectory = Join-Path $PSScriptRoot "MangaReaderV3Web"
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $true

        $frontendProcess = [System.Diagnostics.Process]::Start($startInfo)
        
        # Wait for the server to be ready
        Write-Host "Waiting for frontend to be ready at $url..." -ForegroundColor Yellow
        $maxRetries = 120
        $retryCount = 0
        $isReady = $false

        while (-not $isReady -and $retryCount -lt $maxRetries) {
            Start-Sleep -Seconds 1
            try {
                $request = [System.Net.WebRequest]::Create($url)
                $request.Timeout = 1000
                $response = $request.GetResponse()
                $response.Close()
                $isReady = $true
            }
            catch {
                $retryCount++
                Write-Host "." -NoNewline
            }
        }

        if (-not $isReady) {
            throw "Frontend failed to start within timeout."
        }
        Write-Host "`nFrontend is ready!" -ForegroundColor Green
    }

    Write-Host "Running Tests..." -ForegroundColor Cyan

    # Run the tests
    dotnet test MangaReaderV3.E2ETests --filter "$Filter" --logger "console;verbosity=normal" --logger "trx;LogFileName=frontend_tests.trx"
    
    if ($LASTEXITCODE -eq 0) {
        Write-Host "Tests Passed!" -ForegroundColor Green
    } else {
        Write-Host "Tests Failed!" -ForegroundColor Red
        exit 1
    }

}
catch {
    Write-Error $_
    exit 1
}
finally {
    # Only kill the process if we started it
    if ($frontendProcess -and -not $frontendProcess.HasExited) {
        Write-Host "Stopping frontend..." -ForegroundColor Cyan
        $frontendProcess.Kill()
        $frontendProcess.Dispose()
    }
}
