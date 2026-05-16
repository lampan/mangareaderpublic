-- This script runs when the PostgreSQL Docker container initializes
-- It ensures the pg_trgm extension is available for all databases

-- Enable pg_trgm extension in template1 so all new databases get it automatically
\c template1
CREATE EXTENSION IF NOT EXISTS pg_trgm;

-- Create a function to fix GIN indexes that will be called after migrations
CREATE OR REPLACE FUNCTION fix_gin_indexes() RETURNS void AS $$
BEGIN
    -- Drop existing GIN indexes with unique constraints if they exist
    EXECUTE 'DROP INDEX IF EXISTS "IX_Series_Name"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Authors_Name"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Artists_Name"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Groups_Name"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Events_Name"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Magazines_Name"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Mangas_Title"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Mangas_Description"';
    EXECUTE 'DROP INDEX IF EXISTS "IX_Tags_TagName"';

    -- Create regular B-tree indexes with unique constraints
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS "IX_Series_Name_Unique" ON "Series" ("Name")';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS "IX_Authors_Name_Unique" ON "Authors" ("Name")';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS "IX_Artists_Name_Unique" ON "Artists" ("Name")';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS "IX_Groups_Name_Unique" ON "Groups" ("Name")';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS "IX_Events_Name_Unique" ON "Events" ("Name")';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS "IX_Magazines_Name_Unique" ON "Magazines" ("Name")';

    -- Create GIN indexes for text search (without unique constraints)
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Series_Name_Trgm" ON "Series" USING gin ("Name" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Authors_Name_Trgm" ON "Authors" USING gin ("Name" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Artists_Name_Trgm" ON "Artists" USING gin ("Name" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Groups_Name_Trgm" ON "Groups" USING gin ("Name" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Events_Name_Trgm" ON "Events" USING gin ("Name" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Magazines_Name_Trgm" ON "Magazines" USING gin ("Name" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Mangas_Title_Trgm" ON "Mangas" USING gin ("Title" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Mangas_Description_Trgm" ON "Mangas" USING gin ("Description" gin_trgm_ops)';
    EXECUTE 'CREATE INDEX IF NOT EXISTS "IX_Tags_TagName_Trgm" ON "Tags" USING gin ("TagName" gin_trgm_ops)';
END;
$$ LANGUAGE plpgsql;

-- Comment explaining how to use this function
COMMENT ON FUNCTION fix_gin_indexes() IS 'Call this function after migrations to fix GIN indexes. Example: SELECT fix_gin_indexes();'; 