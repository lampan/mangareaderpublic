# TestEndpoints.ps1
# Script to test if the API endpoints are accessible

# Configuration
$baseUrl = "https://localhost:7001" # Change this to match your API URL
$endpoints = @(
    "/api-docs",
    "/api-docs/redoc",
    "/api-docs/v1/swagger.json",
    "/api/TypeScriptClient/instructions",
    "/api/TypeScriptClient/download",
    "/ts-client-demo.html"
)

Write-Host "Testing API endpoints at $baseUrl" -ForegroundColor Cyan

foreach ($endpoint in $endpoints) {
    $url = "$baseUrl$endpoint"
    Write-Host "Testing $url..." -NoNewline
    
    try {
        $response = Invoke-WebRequest -Uri $url -UseBasicParsing -ErrorAction Stop -SkipCertificateCheck
        Write-Host " SUCCESS (Status: $($response.StatusCode))" -ForegroundColor Green
    }
    catch {
        Write-Host " FAILED" -ForegroundColor Red
        Write-Host "  Error: $($_.Exception.Message)" -ForegroundColor Red
    }
}

Write-Host "`nTroubleshooting Tips:" -ForegroundColor Yellow
Write-Host "1. Make sure the API is running (dotnet run)" -ForegroundColor Yellow
Write-Host "2. Check if the port is available (netstat -ano | findstr :7001)" -ForegroundColor Yellow
Write-Host "3. Verify that NSwag is properly configured in Program.cs" -ForegroundColor Yellow
Write-Host "4. Check if the static files middleware is configured correctly" -ForegroundColor Yellow
Write-Host "5. Look for any errors in the API logs" -ForegroundColor Yellow 