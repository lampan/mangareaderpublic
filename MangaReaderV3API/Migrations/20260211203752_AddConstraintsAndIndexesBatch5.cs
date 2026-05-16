using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaReaderV3API.Migrations
{
    /// <inheritdoc />
    public partial class AddConstraintsAndIndexesBatch5 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Favorites_Mangas_MangaId",
                table: "Favorites");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaArtists_Mangas_MangaId",
                table: "MangaArtists");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaAuthors_Mangas_MangaId",
                table: "MangaAuthors");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaCharacters_Mangas_MangaId",
                table: "MangaCharacters");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaEvents_Mangas_MangaId",
                table: "MangaEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaGroups_Mangas_MangaId",
                table: "MangaGroups");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaMagazines_Mangas_MangaId",
                table: "MangaMagazines");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaPages_Mangas_MangaId",
                table: "MangaPages");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaSeries_Mangas_MangaId",
                table: "MangaSeries");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaTags_Mangas_MangaId",
                table: "MangaTags");

            migrationBuilder.DropIndex(
                name: "IX_Favorites_MangaId",
                table: "Favorites");

            migrationBuilder.DropIndex(
                name: "IX_Favorites_UserId",
                table: "Favorites");

            migrationBuilder.DropIndex(
                name: "IX_FavoriteCategories_UserId",
                table: "FavoriteCategories");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "UserReadingSessions",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "PendingJobs",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_UserReadingSessions_ActiveSession",
                table: "UserReadingSessions",
                columns: new[] { "UserId", "MangaId" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserReadingProgress_IsCompleted",
                table: "UserReadingProgress",
                column: "IsCompleted");

            migrationBuilder.CreateIndex(
                name: "IX_Favorites_MangaId_FavoriteCategoryId_UserId",
                table: "Favorites",
                columns: new[] { "MangaId", "FavoriteCategoryId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Favorites_UserId_FavoriteCategoryId",
                table: "Favorites",
                columns: new[] { "UserId", "FavoriteCategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_FavoriteCategories_UserId_Name",
                table: "FavoriteCategories",
                columns: new[] { "UserId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Favorites_Mangas_MangaId",
                table: "Favorites",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaArtists_Mangas_MangaId",
                table: "MangaArtists",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaAuthors_Mangas_MangaId",
                table: "MangaAuthors",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaCharacters_Mangas_MangaId",
                table: "MangaCharacters",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaEvents_Mangas_MangaId",
                table: "MangaEvents",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaGroups_Mangas_MangaId",
                table: "MangaGroups",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaMagazines_Mangas_MangaId",
                table: "MangaMagazines",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaPages_Mangas_MangaId",
                table: "MangaPages",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaSeries_Mangas_MangaId",
                table: "MangaSeries",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaTags_Mangas_MangaId",
                table: "MangaTags",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Favorites_Mangas_MangaId",
                table: "Favorites");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaArtists_Mangas_MangaId",
                table: "MangaArtists");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaAuthors_Mangas_MangaId",
                table: "MangaAuthors");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaCharacters_Mangas_MangaId",
                table: "MangaCharacters");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaEvents_Mangas_MangaId",
                table: "MangaEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaGroups_Mangas_MangaId",
                table: "MangaGroups");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaMagazines_Mangas_MangaId",
                table: "MangaMagazines");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaPages_Mangas_MangaId",
                table: "MangaPages");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaSeries_Mangas_MangaId",
                table: "MangaSeries");

            migrationBuilder.DropForeignKey(
                name: "FK_MangaTags_Mangas_MangaId",
                table: "MangaTags");

            migrationBuilder.DropIndex(
                name: "IX_UserReadingSessions_ActiveSession",
                table: "UserReadingSessions");

            migrationBuilder.DropIndex(
                name: "IX_UserReadingProgress_IsCompleted",
                table: "UserReadingProgress");

            migrationBuilder.DropIndex(
                name: "IX_Favorites_MangaId_FavoriteCategoryId_UserId",
                table: "Favorites");

            migrationBuilder.DropIndex(
                name: "IX_Favorites_UserId_FavoriteCategoryId",
                table: "Favorites");

            migrationBuilder.DropIndex(
                name: "IX_FavoriteCategories_UserId_Name",
                table: "FavoriteCategories");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "UserReadingSessions");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "PendingJobs");

            migrationBuilder.CreateIndex(
                name: "IX_Favorites_MangaId",
                table: "Favorites",
                column: "MangaId");

            migrationBuilder.CreateIndex(
                name: "IX_Favorites_UserId",
                table: "Favorites",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_FavoriteCategories_UserId",
                table: "FavoriteCategories",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Favorites_Mangas_MangaId",
                table: "Favorites",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaArtists_Mangas_MangaId",
                table: "MangaArtists",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaAuthors_Mangas_MangaId",
                table: "MangaAuthors",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaCharacters_Mangas_MangaId",
                table: "MangaCharacters",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaEvents_Mangas_MangaId",
                table: "MangaEvents",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaGroups_Mangas_MangaId",
                table: "MangaGroups",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaMagazines_Mangas_MangaId",
                table: "MangaMagazines",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaPages_Mangas_MangaId",
                table: "MangaPages",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaSeries_Mangas_MangaId",
                table: "MangaSeries",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MangaTags_Mangas_MangaId",
                table: "MangaTags",
                column: "MangaId",
                principalTable: "Mangas",
                principalColumn: "MangaId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
