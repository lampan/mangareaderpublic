#!/bin/bash

# This script is used to run database migrations in a Docker environment
# It can be used as an init container or as a separate migration job

set -e

# Default values
WAIT_FOR_DB=true
MAX_RETRIES=30
RETRY_INTERVAL=2
COMMAND="migrate"

# Parse arguments
while [[ $# -gt 0 ]]; do
  case $1 in
    --no-wait)
      WAIT_FOR_DB=false
      shift
      ;;
    --max-retries)
      MAX_RETRIES=$2
      shift 2
      ;;
    --retry-interval)
      RETRY_INTERVAL=$2
      shift 2
      ;;
    --command)
      COMMAND=$2
      shift 2
      ;;
    *)
      echo "Unknown option: $1"
      exit 1
      ;;
  esac
done

# Function to check if database is available
check_db() {
  dotnet ef database canconnect --project MangaReaderV3API
  return $?
}

# Wait for database to be available
if [ "$WAIT_FOR_DB" = true ]; then
  echo "Waiting for database to be available..."
  
  RETRIES=0
  until check_db || [ $RETRIES -eq $MAX_RETRIES ]; do
    echo "Database not available yet, retrying in $RETRY_INTERVAL seconds..."
    sleep $RETRY_INTERVAL
    RETRIES=$((RETRIES+1))
  done
  
  if [ $RETRIES -eq $MAX_RETRIES ]; then
    echo "Error: Could not connect to the database after $MAX_RETRIES attempts."
    exit 1
  fi
  
  echo "Database is available."
fi

# Execute the requested command
case $COMMAND in
  migrate)
    echo "Applying database migrations..."
    dotnet ef database update --project MangaReaderV3API
    echo "Migrations applied successfully."
    ;;
  script)
    echo "Generating migration script..."
    dotnet ef migrations script --idempotent --output /migrations/script.sql --project MangaReaderV3API
    echo "Migration script generated successfully."
    ;;
  list)
    echo "Listing migrations..."
    dotnet ef migrations list --project MangaReaderV3API
    ;;
  *)
    echo "Unknown command: $COMMAND"
    echo "Available commands: migrate, script, list"
    exit 1
    ;;
esac

exit 0 