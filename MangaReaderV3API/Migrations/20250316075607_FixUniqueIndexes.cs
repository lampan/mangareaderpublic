using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaReaderV3API.Migrations
{
    /// <inheritdoc />
    public partial class FixUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Mangas_Title",
                table: "Mangas");

            migrationBuilder.RenameIndex(
                name: "IX_Series_Name",
                table: "Series",
                newName: "IX_Series_Name_Unique");

            migrationBuilder.RenameIndex(
                name: "IX_Magazines_Name",
                table: "Magazines",
                newName: "IX_Magazines_Name_Unique");

            migrationBuilder.RenameIndex(
                name: "IX_Groups_Name",
                table: "Groups",
                newName: "IX_Groups_Name_Unique");

            migrationBuilder.RenameIndex(
                name: "IX_Events_Name",
                table: "Events",
                newName: "IX_Events_Name_Unique");

            migrationBuilder.RenameIndex(
                name: "IX_Authors_Name",
                table: "Authors",
                newName: "IX_Authors_Name_Unique");

            migrationBuilder.RenameIndex(
                name: "IX_Artists_Name",
                table: "Artists",
                newName: "IX_Artists_Name_Unique");

            migrationBuilder.CreateIndex(
                name: "IX_MangaSeries_MangaId_SeriesId",
                table: "MangaSeries",
                columns: new[] { "MangaId", "SeriesId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_DateAdded",
                table: "Mangas",
                column: "DateAdded");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_Language",
                table: "Mangas",
                column: "Language");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_LastViewed",
                table: "Mangas",
                column: "LastViewed");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_SearchCount",
                table: "Mangas",
                column: "SearchCount");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_Status",
                table: "Mangas",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_Status_Language",
                table: "Mangas",
                columns: new[] { "Status", "Language" });

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_ViewCount",
                table: "Mangas",
                column: "ViewCount");

            migrationBuilder.CreateIndex(
                name: "IX_MangaAuthors_MangaId_AuthorId",
                table: "MangaAuthors",
                columns: new[] { "MangaId", "AuthorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MangaArtists_MangaId_ArtistId",
                table: "MangaArtists",
                columns: new[] { "MangaId", "ArtistId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MangaSeries_MangaId_SeriesId",
                table: "MangaSeries");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_DateAdded",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_Language",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_LastViewed",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_SearchCount",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_Status",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_Status_Language",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_Mangas_ViewCount",
                table: "Mangas");

            migrationBuilder.DropIndex(
                name: "IX_MangaAuthors_MangaId_AuthorId",
                table: "MangaAuthors");

            migrationBuilder.DropIndex(
                name: "IX_MangaArtists_MangaId_ArtistId",
                table: "MangaArtists");

            migrationBuilder.RenameIndex(
                name: "IX_Series_Name_Unique",
                table: "Series",
                newName: "IX_Series_Name");

            migrationBuilder.RenameIndex(
                name: "IX_Magazines_Name_Unique",
                table: "Magazines",
                newName: "IX_Magazines_Name");

            migrationBuilder.RenameIndex(
                name: "IX_Groups_Name_Unique",
                table: "Groups",
                newName: "IX_Groups_Name");

            migrationBuilder.RenameIndex(
                name: "IX_Events_Name_Unique",
                table: "Events",
                newName: "IX_Events_Name");

            migrationBuilder.RenameIndex(
                name: "IX_Authors_Name_Unique",
                table: "Authors",
                newName: "IX_Authors_Name");

            migrationBuilder.RenameIndex(
                name: "IX_Artists_Name_Unique",
                table: "Artists",
                newName: "IX_Artists_Name");

            migrationBuilder.CreateIndex(
                name: "IX_Mangas_Title",
                table: "Mangas",
                column: "Title");
        }
    }
}