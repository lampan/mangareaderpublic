#!/usr/bin/env pwsh
# Script to run tests with minimal output

param (
    [Parameter(Position = 0)]
    [string]$Filter = "",
    
    [Parameter()]
    [switch]$Quiet,
    
    [Parameter()]
    [switch]$DetailedErrors,
    
    [Parameter()]
    [switch]$SaveOutput,

    [Parameter()]
    [string]$AdditionalArgs = ""
)

# Set environment variables to control logging
$env:DOTNET_ENVIRONMENT = "Test"
$env:ASPNETCORE_ENVIRONMENT = "Test"

# Create a custom logger configuration file
$loggerConfig = @"
{
  "Logging": {
    "LogLevel": {
      "Default": "Warning",
      "Microsoft": "Warning",
      "Microsoft.Hosting.Lifetime": "Warning",
      "Microsoft.EntityFrameworkCore": "Warning",
      "Microsoft.EntityFrameworkCore.Database.Command": "None",
      "MangaReaderAPI": "Warning"
    }
  }
}
"@

$configPath = Join-Path $PSScriptRoot "logger-config.json"
$loggerConfig | Out-File -FilePath $configPath -Encoding utf8

# Always use minimal verbosity for dotnet test, but control console output separately
$testProject = Join-Path $PSScriptRoot "Test.csproj"
$testCommand = "dotnet test `"$testProject`" --settings ""$(Join-Path $PSScriptRoot 'test.runsettings')"" --nologo"

# Use detailed verbosity if requested
if ($DetailedErrors) {
    $testCommand += " --verbosity detailed"
}
else {
    $testCommand += " --verbosity normal"
}

# Add error output options
$testCommand += " --logger ""console;verbosity=normal"""

# Default to excluding E2E tests if no filter is provided
if ($Filter) {
    # If the user provided a filter, we use it as is, 
    # but still suggest they might want to exclude E2E if they didn't specify
    $testCommand += " --filter `"$Filter`""
}
else {
    Write-Host "No filter provided, excluding E2E tests by default..." -ForegroundColor Gray
    $testCommand += " --filter `"TestCategory!=E2E`""
}

if ($AdditionalArgs) {
    $testCommand += " $AdditionalArgs"
}

Write-Host "Running tests..." -ForegroundColor Cyan
$output = Invoke-Expression "$testCommand 2>&1" | Out-String

# Save full output to a temporary file for debugging
$tempOutputPath = Join-Path $PSScriptRoot "TestResults/temp_output.log"
$output | Out-File -FilePath $tempOutputPath -Encoding utf8

# Save output to file if requested
if ($SaveOutput) {
    $timestamp = Get-Date -Format "yyyyMMdd_HHmmss"
    $outputPath = Join-Path $PSScriptRoot "TestResults/test_output_$timestamp.log"
    $output | Out-File -FilePath $outputPath -Encoding utf8
    Write-Host "Test output saved to: $outputPath" -ForegroundColor Cyan
}

# Process the output
if ($LASTEXITCODE -eq 0) {
    Write-Host "All tests passed!" -ForegroundColor Green
    
    # Show test summary even in quiet mode
    $summaryMatch = [regex]::Match($output, "Test summary: total: (\d+), failed: (\d+), succeeded: (\d+), skipped: (\d+), duration: ([\d\.]+)s")
    if ($summaryMatch.Success) {
        Write-Host $summaryMatch.Value -ForegroundColor Green
    }
}
else {
    Write-Host "Some tests failed!" -ForegroundColor Red
    
    # Extract all test names that were run
    $allTestsRun = [regex]::Matches($output, "(?m)^\s*Starting\s+test\s+execution,\s+please\s+wait\.\.\.\r?\n\s*A\s+total\s+of\s+\d+\s+test\s+files\s+matched\s+the\s+specified\s+pattern\.\r?\n(.+?)(?=\r?\n\s*Passed|Failed)")
    if ($allTestsRun.Count -gt 0) {
        Write-Host "Tests run:" -ForegroundColor Cyan
        foreach ($match in $allTestsRun) {
            Write-Host $match.Groups[1].Value -ForegroundColor Cyan
        }
        Write-Host ""
    }
    
    # Always show failed tests, even in quiet mode
    $failedTests = [regex]::Matches($output, "(?m)^\s+Failed\s+(.+?)\s+\[(.+?)\]$")
    if ($failedTests.Count -gt 0) {
        Write-Host "Failed tests:" -ForegroundColor Red
        foreach ($match in $failedTests) {
            $testClass = $match.Groups[2].Value
            $testMethod = $match.Groups[1].Value
            Write-Host "  - $testClass.$testMethod" -ForegroundColor Red
        }
        Write-Host ""
    }
    
    # Extract test names with their namespaces and method names
    $testNames = [regex]::Matches($output, "(?m)^\s+(?:Failed|Error)\s+(.+?)\s+\[(.+?)\]$")
    $failedTestNames = @()
    foreach ($match in $testNames) {
        $testMethod = $match.Groups[1].Value
        $testClass = $match.Groups[2].Value
        $failedTestNames += "$testClass.$testMethod"
    }
    
    # Try to extract test names from the output more aggressively
    if ($failedTestNames.Count -eq 0) {
        # Look for test names in the output
        $moreTestNames = [regex]::Matches($output, "(?m)Test Name:\s+(.+?)(?:\r?\n|$)")
        foreach ($match in $moreTestNames) {
            $failedTestNames += $match.Groups[1].Value
        }
    }
    
    # Extract test method names from assertion messages
    $testMethodNames = @()
    $testMethodPattern = [regex]::new("(?m)Test method (.+?)\s+threw")
    $testMethodMatches = $testMethodPattern.Matches($output)
    foreach ($match in $testMethodMatches) {
        # Clean up the test method name to remove namespace prefixes
        $fullMethodName = $match.Groups[1].Value
        $cleanMethodName = $fullMethodName
        
        # Extract just the class and method name if possible
        if ($fullMethodName -match '([^\.]+\.[^\.]+)$') {
            $cleanMethodName = $matches[1]
        }
        
        $testMethodNames += $cleanMethodName
    }
    
    # If we still don't have test names, try to extract them from the output
    if ($testMethodNames.Count -eq 0) {
        $testMethodPattern2 = [regex]::new("(?m)Test\s+(.+?)\s+failed")
        $testMethodMatches2 = $testMethodPattern2.Matches($output)
        foreach ($match in $testMethodMatches2) {
            $fullMethodName = $match.Groups[1].Value
            
            # Clean up the test method name
            $cleanMethodName = $fullMethodName
            if ($fullMethodName -match '([^\.]+\.[^\.]+)$') {
                $cleanMethodName = $matches[1]
            }
            
            $testMethodNames += $cleanMethodName
        }
    }
    
    # Try to extract from FluentAssertions messages
    if ($testMethodNames.Count -eq 0) {
        $fluentPattern = [regex]::new("(?m)at\s+(.+?)\(\) in (.+?)`\:line (\d+)")
        $fluentMatches = $fluentPattern.Matches($output)
        foreach ($match in $fluentMatches) {
            $methodName = $match.Groups[1].Value
            $filePath = $match.Groups[2].Value
            $lineNumber = $match.Groups[3].Value
            
            # Extract just the method name without the full namespace
            if ($methodName -match '([^\.]+\.[^\.]+)$') {
                $methodName = $matches[1]
            }
            
            # Extract just the filename without the path
            $fileName = [System.IO.Path]::GetFileName($filePath)
            
            $testMethodNames += "$methodName (in $fileName``:$lineNumber)"
        }
    }
    
    # Try to extract from the test output directly
    if ($testMethodNames.Count -eq 0) {
        # Look for test class and method names in the output
        $classMethodPattern = [regex]::new("(?m)^\s*Test\s+Execution\s+Command\s*:\s*(.+?)$")
        $classMethodMatches = $classMethodPattern.Matches($output)
        foreach ($match in $classMethodMatches) {
            $commandLine = $match.Groups[1].Value
            if ($commandLine -match 'name="(.+?)"') {
                $testMethodNames += $matches[1]
            }
        }
    }
    
    # Show error messages with test names
    $errorMessages = [regex]::Matches($output, "(?m)^\s+Error Message:\s*\r?\n\s+(.+?)(?=\s+Stack Trace:|\r?\n\r?\n)")
    if ($errorMessages.Count -gt 0) {
        Write-Host "Error messages:" -ForegroundColor Red
        for ($i = 0; $i -lt [Math]::Min($errorMessages.Count, $failedTestNames.Count); $i++) {
            $testName = $failedTestNames[$i]
            $errorMsg = $errorMessages[$i].Groups[1].Value
            Write-Host "  Test: $testName" -ForegroundColor Red
            Write-Host "  Error: $errorMsg" -ForegroundColor Red
            Write-Host ""
        }
    }
    
    # Extract and show assertion failures with expected vs actual values
    $assertionFailures = [regex]::Matches($output, "(?m)Expected\s+(.+?)\s+to\s+be\s+(.+?),\s+but\s+found\s+(.+?)(?=\.|\r?\n)")
    if ($assertionFailures.Count -gt 0) {
        Write-Host "Assertion Failures:" -ForegroundColor Yellow
        
        # Try to extract test method names from FluentAssertions output
        $fluentAssertionTestNames = @()
        
        # Look for the test class name in the output
        $testClassPattern = [regex]::new("(?m)Test\s+class\s+(.+?),\s+method\s+(.+?)\s")
        $testClassMatches = $testClassPattern.Matches($output)
        foreach ($match in $testClassMatches) {
            $className = $match.Groups[1].Value
            $methodName = $match.Groups[2].Value
            $fluentAssertionTestNames += "$className.$methodName"
        }
        
        # If we couldn't find test class names, try to extract from stack trace
        if ($fluentAssertionTestNames.Count -eq 0) {
            $stackTracePattern = [regex]::new("(?m)at\s+Test\.Integration\.(.+?)\.(.+?)\(")
            $stackTraceMatches = $stackTracePattern.Matches($output)
            foreach ($match in $stackTraceMatches) {
                $className = $match.Groups[1].Value
                $methodName = $match.Groups[2].Value
                $fluentAssertionTestNames += "$className.$methodName"
            }
        }
        
        for ($i = 0; $i -lt $assertionFailures.Count; $i++) {
            $match = $assertionFailures[$i]
            $subject = $match.Groups[1].Value.Trim()
            $expected = $match.Groups[2].Value.Trim()
            $actual = $match.Groups[3].Value.Trim()
            
            # Try to associate the assertion with a test name if possible
            $testName = if ($i -lt $fluentAssertionTestNames.Count) {
                $fluentAssertionTestNames[$i]
            }
            elseif ($i -lt $testMethodNames.Count) { 
                $testMethodNames[$i] 
            }
            elseif ($i -lt $failedTestNames.Count) { 
                $failedTestNames[$i] 
            }
            else { 
                # Look for the test name in the context of this assertion
                $assertionContext = $output.Substring(0, $output.IndexOf($match.Value))
                $contextTestMatch = [regex]::Match($assertionContext, "(?s).*?Test\s+(.+?)\s+failed")
                if ($contextTestMatch.Success) {
                    $contextTestMatch.Groups[1].Value
                }
                else {
                    "Unknown Test"
                }
            }
            
            # Clean up the test name to remove MSBuild output
            if ($testName -match "^-nologo") {
                $testName = "Unknown Test"
            }
            
            Write-Host "  Test: $testName" -ForegroundColor Yellow
            Write-Host "    Subject:  $subject" -ForegroundColor Yellow
            Write-Host "    Expected: $expected" -ForegroundColor Green
            Write-Host "    Actual:   $actual" -ForegroundColor Red
            Write-Host ""
        }
    }
    
    # Show stack traces for better debugging
    if ($DetailedErrors) {
        $stackTraces = [regex]::Matches($output, "(?m)^\s+Stack Trace:\s*\r?\n((?:\s+.+\r?\n)+?)(?=\r?\n\s*\r?\n|\r?\n\s+at)")
        if ($stackTraces.Count -gt 0) {
            Write-Host "Stack Traces:" -ForegroundColor Yellow
            for ($i = 0; $i -lt [Math]::Min($stackTraces.Count, $failedTestNames.Count); $i++) {
                $testName = if ($i -lt $testMethodNames.Count) {
                    $testMethodNames[$i]
                }
                elseif ($i -lt $failedTestNames.Count) {
                    $failedTestNames[$i]
                }
                else {
                    "Unknown Test"
                }
                
                $stackTrace = $stackTraces[$i].Groups[1].Value
                Write-Host "  Test: $testName" -ForegroundColor Yellow
                Write-Host "  Stack Trace:" -ForegroundColor Yellow
                foreach ($line in $stackTrace -split "`r`n") {
                    if ($line.Trim()) {
                        Write-Host "    $($line.Trim())" -ForegroundColor Yellow
                    }
                }
                Write-Host ""
            }
        }
        
        # Extract and show exception details from test output
        $exceptionDetails = [regex]::Matches($output, "(?m)--- EXCEPTION DETAILS ---\r?\n((?:.+\r?\n)+?)------------------------")
        if ($exceptionDetails.Count -gt 0) {
            Write-Host "Exception Details:" -ForegroundColor Magenta
            foreach ($match in $exceptionDetails) {
                $details = $match.Groups[1].Value
                Write-Host $details -ForegroundColor Magenta
                Write-Host ""
            }
        }
    }
    
    # Show test summary
    $summaryMatch = [regex]::Match($output, "Test summary: total: (\d+), failed: (\d+), succeeded: (\d+), skipped: (\d+), duration: ([\d\.]+)s")
    if ($summaryMatch.Success) {
        Write-Host $summaryMatch.Value -ForegroundColor Red
    }
    
    # Options for more information
    if ($Quiet) {
        Write-Host "Run without -Quiet to see full output" -ForegroundColor Yellow
    }
    if (-not $DetailedErrors) {
        Write-Host "Run with -DetailedErrors to see stack traces" -ForegroundColor Yellow
    }
    if (-not $SaveOutput) {
        Write-Host "Run with -SaveOutput to save the test output to a file" -ForegroundColor Yellow
    }
}

# Clean up
Remove-Item -Path $configPath -Force -ErrorAction SilentlyContinue 