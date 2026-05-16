# Stop and remove the isolated development containers
# The -v flag removes the isolated dev volumes as well (optional, remove -v if you want to keep the dev data)
docker compose -f docker-compose.yml -f docker-compose.dev.yml --env-file .env.dev -p mangareader-dev down

Write-Host "Isolated Development Environment stopped!" -ForegroundColor Green
