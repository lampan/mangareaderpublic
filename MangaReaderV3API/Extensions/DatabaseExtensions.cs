using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MangaReaderAPI.Extensions
{
    /// <summary>
    /// Extension methods for database operations
    /// </summary>
    public static class DatabaseExtensions
    {
        /// <summary>
        /// Fixes GIN indexes in PostgreSQL by ensuring they don't have unique constraints
        /// and the pg_trgm extension is installed.
        /// </summary>
        /// <param name="dbContext">The database context</param>
        /// <param name="logger">Optional logger</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task FixGinIndexesAsync(this DbContext dbContext, ILogger? logger = null)
        {
            try
            {
                logger?.LogInformation("Fixing GIN indexes in PostgreSQL...");

                // Ensure we're using a PostgreSQL connection
                if (dbContext.Database.GetDbConnection() is not NpgsqlConnection)
                {
                    logger?.LogWarning("Not a PostgreSQL connection. Skipping GIN index fixes.");
                    return;
                }

                // Create the pg_trgm extension if it doesn't exist
                await dbContext.Database.ExecuteSqlRawAsync("CREATE EXTENSION IF NOT EXISTS pg_trgm");
                logger?.LogInformation("Ensured pg_trgm extension is installed.");

                // Call the fix_gin_indexes function if it exists, otherwise create it
                // First check if the function exists
                var functionExists = await dbContext.Database.ExecuteSqlRawAsync(@"
                    DO $$
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM pg_proc p
                            JOIN pg_namespace n ON p.pronamespace = n.oid
                            WHERE p.proname = 'fix_gin_indexes' AND n.nspname = 'public'
                        ) THEN
                            -- Function already exists, do nothing
                            NULL;
                        ELSE
                            -- Create the function in a separate step
                            NULL;
                        END IF;
                    END
                    $$;");

                // Create the function if it doesn't exist
                await dbContext.Database.ExecuteSqlRawAsync(@"
                    CREATE OR REPLACE FUNCTION fix_gin_indexes() RETURNS void AS $$
                    BEGIN
                        -- Drop existing GIN indexes with unique constraints if they exist
                        DROP INDEX IF EXISTS ""IX_Series_Name"";
                        DROP INDEX IF EXISTS ""IX_Authors_Name"";
                        DROP INDEX IF EXISTS ""IX_Artists_Name"";
                        DROP INDEX IF EXISTS ""IX_Groups_Name"";
                        DROP INDEX IF EXISTS ""IX_Events_Name"";
                        DROP INDEX IF EXISTS ""IX_Magazines_Name"";
                        DROP INDEX IF EXISTS ""IX_Mangas_Title"";
                        DROP INDEX IF EXISTS ""IX_Mangas_Description"";
                        DROP INDEX IF EXISTS ""IX_Tags_TagName"";

                        -- Create regular B-tree indexes with unique constraints
                        CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Series_Name_Unique"" ON ""Series"" (""Name"");
                        CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Authors_Name_Unique"" ON ""Authors"" (""Name"");
                        CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Artists_Name_Unique"" ON ""Artists"" (""Name"");
                        CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Groups_Name_Unique"" ON ""Groups"" (""Name"");
                        CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Events_Name_Unique"" ON ""Events"" (""Name"");
                        CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Magazines_Name_Unique"" ON ""Magazines"" (""Name"");

                        -- Create GIN indexes for text search (without unique constraints)
                        CREATE INDEX IF NOT EXISTS ""IX_Series_Name_Trgm"" ON ""Series"" USING gin (""Name"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Authors_Name_Trgm"" ON ""Authors"" USING gin (""Name"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Artists_Name_Trgm"" ON ""Artists"" USING gin (""Name"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Groups_Name_Trgm"" ON ""Groups"" USING gin (""Name"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Events_Name_Trgm"" ON ""Events"" USING gin (""Name"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Magazines_Name_Trgm"" ON ""Magazines"" USING gin (""Name"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Mangas_Title_Trgm"" ON ""Mangas"" USING gin (""Title"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Mangas_Description_Trgm"" ON ""Mangas"" USING gin (""Description"" gin_trgm_ops);
                        CREATE INDEX IF NOT EXISTS ""IX_Tags_TagName_Trgm"" ON ""Tags"" USING gin (""TagName"" gin_trgm_ops);
                    END;
                    $$ LANGUAGE plpgsql;");

                // Call the function to fix the indexes
                await dbContext.Database.ExecuteSqlRawAsync("SELECT fix_gin_indexes()");
                logger?.LogInformation("Successfully fixed GIN indexes.");
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Error fixing GIN indexes: {Message}", ex.Message);
                throw;
            }
        }
    }
}