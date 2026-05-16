@echo off
REM Script to run tests with minimal output

if "%1"=="--quiet" (
    powershell -ExecutionPolicy Bypass -File run-tests.ps1 -Quiet
) else if "%2"=="--quiet" (
    powershell -ExecutionPolicy Bypass -File run-tests.ps1 "%1" -Quiet
) else if "%1"=="" (
    powershell -ExecutionPolicy Bypass -File run-tests.ps1
) else (
    powershell -ExecutionPolicy Bypass -File run-tests.ps1 "%1"
) 