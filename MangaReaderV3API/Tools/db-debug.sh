#!/bin/bash

# This script provides various debugging options for PostgreSQL in Docker

set -e

# Default values
DB_HOST=${DB_HOST:-postgres}
DB_PORT=${DB_PORT:-5432}
DB_NAME=${DB_NAME:-mangareader}
DB_USER=${DB_USER:-mangauser}
DB_PASSWORD=${DB_PASSWORD:-mangapassword}
COMMAND="shell"

# Parse arguments
while [[ $# -gt 0 ]]; do
  case $1 in
    --command|-c)
      COMMAND=$2
      shift 2
      ;;
    --query|-q)
      QUERY=$2
      shift 2
      ;;
    --output|-o)
      OUTPUT_FILE=$2
      shift 2
      ;;
    --help|-h)
      COMMAND="help"
      shift
      ;;
    *)
      echo "Unknown option: $1"
      exit 1
      ;;
  esac
done

# Function to show help
show_help() {
  echo "Database Debugging Tool"
  echo "Usage: ./db-debug.sh [options]"
  echo ""
  echo "Options:"
  echo "  --command, -c    Command to execute (shell, query, tables, schema, dump)"
  echo "  --query, -q      SQL query to execute (for query command)"
  echo "  --output, -o     Output file (for dump command)"
  echo "  --help, -h       Show this help message"
  echo ""
  echo "Examples:"
  echo "  ./db-debug.sh                          # Open interactive psql shell"
  echo "  ./db-debug.sh -c query -q \"SELECT * FROM \"Users\" LIMIT 5\"  # Run a query"
  echo "  ./db-debug.sh -c tables               # List all tables"
  echo "  ./db-debug.sh -c schema -q \"Users\"    # Show schema for a table"
  echo "  ./db-debug.sh -c dump -o backup.sql   # Dump database to a file"
}

# Function to execute a query
execute_query() {
  if [ -z "$QUERY" ]; then
    echo "Error: No query specified. Use --query option."
    exit 1
  fi
  
  echo "Executing query: $QUERY"
  PGPASSWORD=$DB_PASSWORD psql -h $DB_HOST -p $DB_PORT -U $DB_USER -d $DB_NAME -c "$QUERY"
}

# Function to list tables
list_tables() {
  echo "Listing all tables in database $DB_NAME:"
  PGPASSWORD=$DB_PASSWORD psql -h $DB_HOST -p $DB_PORT -U $DB_USER -d $DB_NAME -c "\dt"
}

# Function to show table schema
show_schema() {
  if [ -z "$QUERY" ]; then
    echo "Error: No table specified. Use --query option to specify table name."
    exit 1
  fi
  
  echo "Showing schema for table $QUERY:"
  PGPASSWORD=$DB_PASSWORD psql -h $DB_HOST -p $DB_PORT -U $DB_USER -d $DB_NAME -c "\d $QUERY"
}

# Function to dump database
dump_database() {
  if [ -z "$OUTPUT_FILE" ]; then
    OUTPUT_FILE="$DB_NAME-$(date +%Y%m%d%H%M%S).sql"
  fi
  
  echo "Dumping database $DB_NAME to $OUTPUT_FILE..."
  PGPASSWORD=$DB_PASSWORD pg_dump -h $DB_HOST -p $DB_PORT -U $DB_USER -d $DB_NAME -f "$OUTPUT_FILE"
  echo "Database dumped successfully to $OUTPUT_FILE"
}

# Execute the requested command
case $COMMAND in
  shell)
    echo "Opening interactive psql shell for database $DB_NAME..."
    PGPASSWORD=$DB_PASSWORD psql -h $DB_HOST -p $DB_PORT -U $DB_USER -d $DB_NAME
    ;;
  query)
    execute_query
    ;;
  tables)
    list_tables
    ;;
  schema)
    show_schema
    ;;
  dump)
    dump_database
    ;;
  help)
    show_help
    ;;
  *)
    echo "Unknown command: $COMMAND"
    show_help
    exit 1
    ;;
esac

exit 0 