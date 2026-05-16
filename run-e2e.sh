#!/bin/bash
set -e

FILE="docker-compose.e2e.yml"
SERVICE="playwright"
FAST=false
CLEAN=false

# Parse arguments
for arg in "$@"
do
    case $arg in
        -Fast|--fast)
        FAST=true
        shift
        ;;
        -Clean|--clean)
        CLEAN=true
        shift
        ;;
    esac
done

if [ "$CLEAN" = true ]; then
    echo "Cleaning up containers..."
    docker-compose -f $FILE down
fi

BUILD_FLAG="--build"
if [ "$FAST" = true ]; then
    echo "Fast mode enabled: Skipping build..."
    BUILD_FLAG=""
else
    echo "Building containers (use -Fast to skip)..."
fi

echo "Starting E2E tests..."
echo "Running: docker-compose -f $FILE up $BUILD_FLAG --exit-code-from $SERVICE"
docker-compose -f $FILE up $BUILD_FLAG --exit-code-from $SERVICE
