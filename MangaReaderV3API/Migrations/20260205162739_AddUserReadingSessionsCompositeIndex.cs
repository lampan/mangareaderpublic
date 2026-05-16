using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaReaderV3API.Migrations
{
    /// <inheritdoc />
    public partial class AddUserReadingSessionsCompositeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_UserReadingSessions_UserId_MangaId_EndedAt",
                table: "UserReadingSessions",
                columns: new[] { "UserId", "MangaId", "EndedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserReadingSessions_UserId_MangaId_EndedAt",
                table: "UserReadingSessions");
        }
    }
}
