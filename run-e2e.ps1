param (
    [switch]$Fast,
    [switch]$Clean,
    [switch]$NoTeardown,
    [string]$Filter,
    [switch]$NoPreflight
)

$file = "docker-compose.e2e.yml"
$service = "playwright"
$trxFile = "e2e_results.trx"
$project = "mangareader-e2e"
$infraServices = @(
    "postgres",
    "redis",
    "rabbitmq",
    "migrations",
    "api",
    "web",
    "web-blazor",
    "web-htmx",
    "gateway-e2e"
)

function Assert-DockerHealthy {
    $null = docker info 2>$null
    if ($LASTEXITCODE -ne 0) {
        throw "Docker daemon is not healthy/reachable. Start or restart Docker Desktop and retry."
    }
}

function Show-E2EDiagnostics {
    Write-Host "`nCollecting E2E diagnostics..." -ForegroundColor Yellow
    & docker-compose -f $file -p $project ps
    & docker-compose -f $file -p $project logs --tail=120 api gateway-e2e web web-blazor web-htmx playwright
}

function Cleanup-E2EStack {
    Write-Host "Cleaning up E2E stack..." -ForegroundColor Yellow
    & docker-compose -f $file -p $project down --remove-orphans
}

# Prevent stale report confusion from previous runs.
if (Test-Path $trxFile) {
    Remove-Item $trxFile -Force -ErrorAction SilentlyContinue
}

try {
    if (-not $NoPreflight) {
        Assert-DockerHealthy
    }
}
catch {
    Write-Error $_
    exit 1
}

if ($Clean) {
    Write-Host "Cleaning up containers and volumes..."
    docker-compose -f $file -p $project down -v
}

$buildFlag = "--build"
if ($Fast) {
    Write-Host "Fast mode enabled: Skipping build..."
    $buildFlag = ""
}
else {
    Write-Host "Building containers (use -Fast to skip)..."
}

Write-Host "Starting infrastructure..."
$upArgs = @("-f", $file, "-p", $project, "up", "-d")
if (-not $Fast) {
    $upArgs += "--build"
}
$upArgs += $infraServices
& docker-compose $upArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to start E2E docker infrastructure."
    Show-E2EDiagnostics
    exit $LASTEXITCODE
}

Write-Host "Running Playwright tests..."
$testCommand = "sleep 10 && dotnet test --logger 'console;verbosity=normal' --logger 'trx;LogFileName=../../e2e_results.trx'"

if (-not [string]::IsNullOrEmpty($Filter)) {
    Write-Host "Running with filter: $Filter"
    $testCommand += " --filter `"$Filter`""
}
else {
    Write-Host "Running E2E tests (Excluding MockTests)..."
    # Filter out MockTests to separate them from the E2E pipeline
    $testCommand += " --filter `"FullyQualifiedName!~MockTests`"" 
}

# Run the command inside the playwright container
& docker-compose -f $file -p $project run --rm --use-aliases $service sh -c "$testCommand"
$testResult = $LASTEXITCODE

if ($testResult -ne 0) {
    Write-Error "Tests failed!"
    Show-E2EDiagnostics
}
else {
    Write-Host "Tests passed!"
}

Write-Host "Test Results saved to: $(Resolve-Path .\$trxFile -ErrorAction SilentlyContinue)"

if (-not $NoTeardown) {
    Cleanup-E2EStack
}
else {
    Write-Host "Skipping teardown as requested."
}

# --- Custom Performance Summary Reporter ---
$trxPath = Resolve-Path $trxFile -ErrorAction SilentlyContinue

if ($trxPath -and (Test-Path $trxPath)) {
    try {
        [xml]$trx = Get-Content $trxPath
        $ns = @{ ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010" }

        # --- Performance Metric Highlights ---
        Write-Host "`n==================================================================" -ForegroundColor Cyan
        Write-Host "                   PERFORMANCE METRICS                            " -ForegroundColor Cyan
        Write-Host "==================================================================`n"

        # 1. Map TestId to ClassName
        $testDefs = Select-Xml -Xml $trx -XPath "//ns:TestDefinitions/ns:UnitTest" -Namespace $ns
        $testIdToClass = @{}
        foreach ($def in $testDefs) {
            $id = $def.Node.id
            $fullClassName = $def.Node.TestMethod.className
            # Get just the class name (last part after dot)
            if ($fullClassName -match "\.([^.]+)$") {
                $className = $matches[1]
            }
            else {
                $className = $fullClassName
            }
            $testIdToClass[$id] = $className
        }

        # 2. Extract Performance Metrics from Global StdOut
        $globalStdOut = Select-Xml -Xml $trx -XPath "//ns:ResultSummary/ns:Output/ns:StdOut" -Namespace $ns
        $perfData = @()
        
        if ($globalStdOut) {
            $lines = $globalStdOut.Node.InnerText -split "`r`n"
            foreach ($line in $lines) {
                # Capture explicit performance metrics (e.g., "Navigation Time: 34.30ms" or "[Performance]")
                if ($line -match "(: \d+(\.\d+)?ms)|(\[Performance\])") {
                    # Exclude Start/End test logs
                    if ($line -notmatch "^(Start|End) Test:") {
                        $perfData += [PSCustomObject]@{ Metric = $line.Trim() }
                    }
                }
            }
        }

        if ($perfData.Count -gt 0) {
            $perfData | Format-Table -AutoSize | Out-String | Write-Host -ForegroundColor Green
        }
        else {
            Write-Host "No explicit performance metrics found." -ForegroundColor Yellow
        }

        # 3. Process Test Results
        $results = Select-Xml -Xml $trx -XPath "//ns:UnitTestResult" -Namespace $ns
        $allTests = @()

        foreach ($result in $results) {
            $node = $result.Node
            $testName = $node.testName
            $testId = $node.testId
            $outcome = $node.outcome
            
            # Duration parsing
            $durationStr = $node.duration
            $totalMs = 0
            if ($durationStr -as [TimeSpan]) {
                $totalMs = ([TimeSpan]$durationStr).TotalMilliseconds
            }

            $className = $testIdToClass[$testId]
            if (-not $className) { $className = "Other" }

            $allTests += [PSCustomObject]@{
                ClassName = $className
                TestName  = $testName
                Outcome   = $outcome
                TotalMs   = [math]::Round($totalMs, 0)
            }
        }
        
        # --- Full Suite Summary ---
        Write-Host "`n==================================================================" -ForegroundColor Cyan
        Write-Host "                   FULL TEST SUITE SUMMARY                        " -ForegroundColor Cyan
        Write-Host "==================================================================`n"
        
        $allTests | Group-Object ClassName | ForEach-Object { 
            Write-Host "[$($_.Name)]" -ForegroundColor Magenta
            $_.Group | Select-Object TestName, Outcome, @{N = 'Duration (ms)'; E = { $_.TotalMs } } | Sort-Object 'Duration (ms)' -Descending | Format-Table -AutoSize | Out-String | Write-Host
        }

        Write-Host "Full Report: $trxPath" -ForegroundColor Gray
    }
    catch {
        Write-Host "Failed to parse test report: $_" -ForegroundColor Red
    }
    Write-Host "`n==================================================================" -ForegroundColor Cyan
}

exit $testResult
