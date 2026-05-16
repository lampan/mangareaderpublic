using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaReaderV3API.Migrations
{
    /// <inheritdoc />
    public partial class MakeFilePathUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // First, clean up any duplicate FilePath entries (keep the one with lowest MangaId)
            // This must run BEFORE creating the unique index
            migrationBuilder.Sql(@"
                DELETE FROM ""Mangas"" m1
                WHERE m1.""MangaId"" NOT IN (
                    SELECT MIN(m2.""MangaId"")
                    FROM ""Mangas"" m2
                    WHERE m2.""FilePath"" IS NOT NULL
                    GROUP BY m2.""FilePath""
                )
                AND m1.""FilePath"" IN (
                    SELECT ""FilePath""
                    FROM ""Mangas""
                    WHERE ""FilePath"" IS NOT NULL
                    GROUP BY ""FilePath""
                    HAVING COUNT(*) > 1
                );
            ");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_FilePath",
                table: "Mangas");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_FilePath",
                table: "Mangas",
                column: "FilePath",
                unique: true,
                filter: "\"FilePath\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Mangas_FilePath",
                table: "Mangas");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_FilePath",
                table: "Mangas",
                column: "FilePath");
        }
    }
}
