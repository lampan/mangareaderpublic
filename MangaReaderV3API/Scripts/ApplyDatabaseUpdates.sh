#!/bin/bash
# Script to automate database updates and fix GIN indexes

set -e

# Get script directory and API directory
SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
API_DIR="$(dirname "$SCRIPT_DIR")"

echo -e "\e[36mStarting database update process...\e[0m"

# Step 1: Navigate to the API directory
cd "$API_DIR"
echo -e "\e[90mCurrent directory: $(pwd)\e[0m"

# Step 2: Apply the migration to update the database schema
echo -e "\e[33mApplying database migrations...\e[0m"
dotnet ef database update
if [ $? -ne 0 ]; then
    echo -e "\e[31mError applying migrations. Exiting.\e[0m"
    exit 1
fi
echo -e "\e[32mMigrations applied successfully.\e[0m"

# Step 3: Execute the SQL script to fix GIN indexes
echo -e "\e[33mExecuting SQL script to fix GIN indexes...\e[0m"

# Extract connection string from appsettings.json
CONNECTION_STRING=$(grep -o '"DefaultConnection": *"[^"]*"' appsettings.json | cut -d'"' -f4)

# Extract database name from connection string
DB_NAME=$(echo "$CONNECTION_STRING" | grep -o "Database=[^;]*" | cut -d'=' -f2)
if [ -z "$DB_NAME" ]; then
    echo -e "\e[31mCould not extract database name from connection string. Please check appsettings.json.\e[0m"
    exit 1
fi

# Extract host, port, username from connection string
HOST=$(echo "$CONNECTION_STRING" | grep -o "Host=[^;]*" | cut -d'=' -f2)
PORT=$(echo "$CONNECTION_STRING" | grep -o "Port=[^;]*" | cut -d'=' -f2)
USERNAME=$(echo "$CONNECTION_STRING" | grep -o "Username=[^;]*" | cut -d'=' -f2)

# Run the SQL script using psql
SQL_SCRIPT_PATH="$SCRIPT_DIR/FixGinIndexes.sql"
echo -e "\e[90mRunning SQL script: $SQL_SCRIPT_PATH\e[0m"
echo -e "\e[90mOn database: $DB_NAME\e[0m"

if [ -z "$HOST" ] || [ -z "$PORT" ] || [ -z "$USERNAME" ]; then
    echo -e "\e[33mCould not extract connection details. Using default psql connection.\e[0m"
    psql -d "$DB_NAME" -f "$SQL_SCRIPT_PATH"
else
    psql -h "$HOST" -p "$PORT" -U "$USERNAME" -d "$DB_NAME" -f "$SQL_SCRIPT_PATH"
fi

if [ $? -ne 0 ]; then
    echo -e "\e[31mError executing SQL script. Exiting.\e[0m"
    exit 1
fi

echo -e "\e[32mSQL script executed successfully.\e[0m"
echo -e "\e[36mDatabase update process completed successfully!\e[0m" 