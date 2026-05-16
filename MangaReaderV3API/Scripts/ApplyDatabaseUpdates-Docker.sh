#!/bin/bash
# Script to automate database updates and fix GIN indexes in Docker environment

set -e

echo -e "\e[36mStarting database update process in Docker environment...\e[0m"

# Step 1: Apply the migration to update the database schema
echo -e "\e[33mApplying database migrations...\e[0m"
dotnet ef database update
if [ $? -ne 0 ]; then
    echo -e "\e[31mError applying migrations. Exiting.\e[0m"
    exit 1
fi
echo -e "\e[32mMigrations applied successfully.\e[0m"

# Step 2: Execute the SQL script to fix GIN indexes
echo -e "\e[33mExecuting SQL script to fix GIN indexes...\e[0m"

# Get the SQL script path
SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
SQL_SCRIPT_PATH="$SCRIPT_DIR/FixGinIndexes.sql"
echo -e "\e[90mSQL script path: $SQL_SCRIPT_PATH\e[0m"

# Extract connection details from environment variables
# These should be set in the Docker environment
DB_HOST=${POSTGRES_HOST:-localhost}
DB_PORT=${POSTGRES_PORT:-5432}
DB_NAME=${POSTGRES_DB:-mangareader}
DB_USER=${POSTGRES_USER:-mangauser}
DB_PASSWORD=${POSTGRES_PASSWORD:-mangapassword}

echo -e "\e[90mDatabase connection details:\e[0m"
echo -e "\e[90m  Host: $DB_HOST\e[0m"
echo -e "\e[90m  Port: $DB_PORT\e[0m"
echo -e "\e[90m  Database: $DB_NAME\e[0m"
echo -e "\e[90m  User: $DB_USER\e[0m"

# Create a temporary .pgpass file for passwordless connection
echo "$DB_HOST:$DB_PORT:$DB_NAME:$DB_USER:$DB_PASSWORD" > ~/.pgpass
chmod 600 ~/.pgpass

# Run the SQL script using psql
echo -e "\e[33mExecuting SQL script...\e[0m"
PGPASSFILE=~/.pgpass psql -h "$DB_HOST" -p "$DB_PORT" -U "$DB_USER" -d "$DB_NAME" -f "$SQL_SCRIPT_PATH"

if [ $? -ne 0 ]; then
    echo -e "\e[31mError executing SQL script. Exiting.\e[0m"
    # Clean up
    rm -f ~/.pgpass
    exit 1
fi

# Clean up
rm -f ~/.pgpass

echo -e "\e[32mSQL script executed successfully.\e[0m"
echo -e "\e[36mDatabase update process completed successfully!\e[0m" 