# This script starts the isolated development database infrastructure
# It uses the dev-specific override files to avoid conflicting with the live application.

Write-Host "Starting isolated development database infrastructure..." -ForegroundColor Cyan

# Bring up only the backing services (postgres, redis, rabbitmq) for local debugging
docker compose -f docker-compose.yml -f docker-compose.dev.yml --env-file .env.dev -p mangareader-dev up -d postgres redis rabbitmq

if ($LASTEXITCODE -eq 0) {
    Write-Host ""
    Write-Host "Dev infrastructure started successfully!" -ForegroundColor Green
    Write-Host "You can now hit F5 in VS Code to debug the API." -ForegroundColor Yellow
} else {
    Write-Host ""
    Write-Host "Failed to start dev infrastructure." -ForegroundColor Red
}
