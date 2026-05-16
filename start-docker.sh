#!/bin/bash
set -e

# Default values
ENVIRONMENT="dev"
BUILD=false
DOWN=false

# Parse arguments
while [[ $# -gt 0 ]]; do
  case $1 in
    --env=*)
      ENVIRONMENT="${1#*=}"
      shift
      ;;
    --build)
      BUILD=true
      shift
      ;;
    --down)
      DOWN=true
      shift
      ;;
    *)
      echo "Unknown option: $1"
      echo "Usage: $0 [--env=dev|prod|debug] [--build] [--down]"
      exit 1
      ;;
  esac
done

# Validate environment
if [[ "$ENVIRONMENT" != "dev" && "$ENVIRONMENT" != "prod" && "$ENVIRONMENT" != "debug" ]]; then
  echo "Invalid environment: $ENVIRONMENT"
  echo "Valid environments: dev, prod, debug"
  exit 1
fi

# Bootstrap .env on first run by copying .env.example if it exists
if [ ! -f .env ]; then
  if [ -f .env.example ]; then
    echo "No .env found. Copying .env.example to .env..."
    cp .env.example .env
    echo ".env created. Review it and adjust credentials before exposing the app to the network."
  else
    echo "Missing .env and .env.example. At least one is required to start the stack."
    exit 1
  fi
fi

# Load environment variables from .env file
echo "Loading environment variables from .env file"
set -a
. ./.env
set +a

# Auto-create manga / thumbnail folders so bind mounts don't bind to nothing
[ -n "$MANGA_FOLDER_HOST_PATH" ] && [ ! -d "$MANGA_FOLDER_HOST_PATH" ] && {
  echo "Creating manga folder: $MANGA_FOLDER_HOST_PATH"
  mkdir -p "$MANGA_FOLDER_HOST_PATH"
}
[ -n "$THUMBNAIL_HOST_PATH" ] && [ ! -d "$THUMBNAIL_HOST_PATH" ] && {
  echo "Creating thumbnails folder: $THUMBNAIL_HOST_PATH"
  mkdir -p "$THUMBNAIL_HOST_PATH"
}
[ -n "$EXTERNAL_MANGA_HOST_PATH" ] && [ ! -d "$EXTERNAL_MANGA_HOST_PATH" ] && {
  echo "Creating optional external library folder: $EXTERNAL_MANGA_HOST_PATH"
  mkdir -p "$EXTERNAL_MANGA_HOST_PATH"
}

# Ensure required pinned Docker volumes exist
for vol in mangareaderv3_postgres-data mangareaderv3_redis-data mangareaderv3_rabbitmq-data; do
  if ! docker volume inspect "$vol" >/dev/null 2>&1; then
    echo "Creating missing volume: $vol"
    docker volume create "$vol" >/dev/null
  fi
done

# Define Docker Compose command based on environment
COMPOSE_FILES="-f docker-compose.yml"
case $ENVIRONMENT in
  prod)
    COMPOSE_FILES="$COMPOSE_FILES -f docker-compose.prod.yml"
    echo "Using production configuration"
    ;;
  debug)
    COMPOSE_FILES="-f docker-compose.debug.yml"
    echo "Using debug configuration"
    ;;
  *)
    echo "Using development configuration"
    ;;
esac

# Determine the action to take
if [ "$DOWN" = true ]; then
  echo "Stopping containers..."
  docker-compose $COMPOSE_FILES down
else
  BUILD_FLAG=""
  if [ "$BUILD" = true ]; then
    BUILD_FLAG="--build"
  fi
  
  echo "Starting containers..."
  docker-compose $COMPOSE_FILES up -d $BUILD_FLAG
  
  # Display container status
  docker-compose $COMPOSE_FILES ps
  
  # Display access URLs
  echo ""
  echo "Access the application at:"
  echo "  Gateway (start here):  http://localhost:${GATEWAY_PORT:-38081}"
  echo "  Blazor WASM frontend:  http://localhost:${FRONTEND_PORT:-5101}"
  echo "  Blazor Web App:        http://localhost:${BLAZOR_FRONTEND_PORT:-5102}/new/"
  echo "  HTMX frontend:         http://localhost:${HTMX_FRONTEND_PORT:-5103}/htmx/"
  echo "  API + Swagger docs:    http://localhost:${API_PORT:-5002}/api-docs"
  echo ""
  echo "Default login: admin@example.com / SecurePassword123!  (change in .env)"
fi 