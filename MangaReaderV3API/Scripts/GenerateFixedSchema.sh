#!/bin/bash
# Script to generate a fixed SQL schema with proper GIN indexes

set -e

# Get script directory and API directory
SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
API_DIR="$(dirname "$SCRIPT_DIR")"

echo -e "\e[36mStarting schema generation process...\e[0m"

# Step 1: Navigate to the API directory
cd "$API_DIR"
echo -e "\e[90mCurrent directory: $(pwd)\e[0m"

# Step 2: Generate the SQL script from the current model
echo -e "\e[33mGenerating SQL script from the current model...\e[0m"
OUTPUT_PATH="$SCRIPT_DIR/GeneratedSchema.sql"
dotnet ef dbcontext script -o "$OUTPUT_PATH"
if [ $? -ne 0 ]; then
    echo -e "\e[31mError generating SQL script. Exiting.\e[0m"
    exit 1
fi
echo -e "\e[32mSQL script generated successfully at: $OUTPUT_PATH\e[0m"

# Step 3: Append the GIN index fixes to the generated script
echo -e "\e[33mAppending GIN index fixes to the generated script...\e[0m"
GIN_FIXES_PATH="$SCRIPT_DIR/FixGinIndexes.sql"

# Add a separator and comment
echo -e "\n\n-- ========================================================" >> "$OUTPUT_PATH"
echo -e "-- GIN INDEX FIXES - APPLIED AFTER SCHEMA CREATION" >> "$OUTPUT_PATH"
echo -e "-- ========================================================\n" >> "$OUTPUT_PATH"

# Append the GIN fixes to the generated script
cat "$GIN_FIXES_PATH" >> "$OUTPUT_PATH"

echo -e "\e[32mGIN index fixes appended successfully.\e[0m"

# Step 4: Create a final script that includes the pg_trgm extension at the beginning
echo -e "\e[33mCreating final schema script with pg_trgm extension...\e[0m"
FINAL_SCRIPT_PATH="$SCRIPT_DIR/CompleteSchema.sql"

# Create extension command
echo -e "-- Enable the pg_trgm extension for text search capabilities\nCREATE EXTENSION IF NOT EXISTS pg_trgm;\n\n" > "$FINAL_SCRIPT_PATH"

# Append the generated script
cat "$OUTPUT_PATH" >> "$FINAL_SCRIPT_PATH"

echo -e "\e[32mComplete schema script generated successfully at: $FINAL_SCRIPT_PATH\e[0m"
echo -e "\e[36mSchema generation process completed successfully!\e[0m" 