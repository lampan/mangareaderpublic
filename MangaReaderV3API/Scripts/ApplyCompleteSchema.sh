#!/bin/bash
# Script to apply the complete schema to a new database

set -e

# Get script directory and API directory
SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
API_DIR="$(dirname "$SCRIPT_DIR")"

echo -e "\e[36mStarting schema application process...\e[0m"

# Step 1: Navigate to the API directory
cd "$API_DIR"
echo -e "\e[90mCurrent directory: $(pwd)\e[0m"

# Step 2: Extract database connection details from appsettings.json
echo -e "\e[33mExtracting database connection details...\e[0m"
CONNECTION_STRING=$(grep -o '"DefaultConnection": *"[^"]*"' appsettings.json | cut -d'"' -f4)

# Extract database name from connection string
DB_NAME=$(echo "$CONNECTION_STRING" | grep -o "Database=[^;]*" | cut -d'=' -f2)
if [ -z "$DB_NAME" ]; then
    echo -e "\e[31mCould not extract database name from connection string. Please check appsettings.json.\e[0m"
    exit 1
fi

# Extract host, port, username, password from connection string
DB_HOST=$(echo "$CONNECTION_STRING" | grep -o "Host=[^;]*" | cut -d'=' -f2)
PORT=$(echo "$CONNECTION_STRING" | grep -o "Port=[^;]*" | cut -d'=' -f2)
USERNAME=$(echo "$CONNECTION_STRING" | grep -o "Username=[^;]*" | cut -d'=' -f2)
PASSWORD=$(echo "$CONNECTION_STRING" | grep -o "Password=[^;]*" | cut -d'=' -f2)

if [ -z "$DB_HOST" ] || [ -z "$PORT" ] || [ -z "$USERNAME" ] || [ -z "$PASSWORD" ]; then
    echo -e "\e[31mCould not extract all connection details. Please check appsettings.json.\e[0m"
    exit 1
fi

echo -e "\e[90mDatabase connection details:\e[0m"
echo -e "\e[90m  Host: $DB_HOST\e[0m"
echo -e "\e[90m  Port: $PORT\e[0m"
echo -e "\e[90m  Database: $DB_NAME\e[0m"
echo -e "\e[90m  Username: $USERNAME\e[0m"

# Step 3: Check if psql is available
if ! command -v psql &> /dev/null; then
    echo -e "\e[31mPostgreSQL client (psql) not found. Please install PostgreSQL client tools.\e[0m"
    echo -e "\e[33mYou can manually apply the schema using the CompleteSchema.sql file.\e[0m"
    exit 1
fi

PSQL_VERSION=$(psql --version)
echo -e "\e[32mPostgreSQL client found: $PSQL_VERSION\e[0m"

# Step 4: Check if the database exists
echo -e "\e[33mChecking if database exists...\e[0m"
export PGPASSWORD="$PASSWORD"
DB_EXISTS=$(psql -h "$DB_HOST" -p "$PORT" -U "$USERNAME" -d postgres -t -c "SELECT 1 FROM pg_database WHERE datname='$DB_NAME'" 2>/dev/null || echo "")

if [[ $DB_EXISTS == *"1"* ]]; then
    echo -e "\e[33mDatabase '$DB_NAME' already exists.\e[0m"
    read -p "Do you want to drop and recreate the database? (y/n) " -n 1 -r
    echo
    if [[ $REPLY =~ ^[Yy]$ ]]; then
        echo -e "\e[33mDropping database '$DB_NAME'...\e[0m"
        psql -h "$DB_HOST" -p "$PORT" -U "$USERNAME" -d postgres -c "DROP DATABASE \"$DB_NAME\""
        if [ $? -ne 0 ]; then
            echo -e "\e[31mError dropping database. Exiting.\e[0m"
            exit 1
        fi
        echo -e "\e[32mDatabase dropped successfully.\e[0m"
    else
        echo -e "\e[33mAborting. Please manually apply the schema if needed.\e[0m"
        exit 0
    fi
fi

# Step 5: Create the database
echo -e "\e[33mCreating database '$DB_NAME'...\e[0m"
psql -h "$DB_HOST" -p "$PORT" -U "$USERNAME" -d postgres -c "CREATE DATABASE \"$DB_NAME\""
if [ $? -ne 0 ]; then
    echo -e "\e[31mError creating database. Exiting.\e[0m"
    exit 1
fi
echo -e "\e[32mDatabase created successfully.\e[0m"

# Step 6: Apply the schema
echo -e "\e[33mApplying schema to database...\e[0m"
SCHEMA_PATH="$SCRIPT_DIR/CompleteSchema.sql"
psql -h "$DB_HOST" -p "$PORT" -U "$USERNAME" -d "$DB_NAME" -f "$SCHEMA_PATH"
if [ $? -ne 0 ]; then
    echo -e "\e[31mError applying schema. Exiting.\e[0m"
    exit 1
fi
echo -e "\e[32mSchema applied successfully.\e[0m"

echo -e "\e[36mSchema application process completed successfully!\e[0m" 