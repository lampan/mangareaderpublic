using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaReaderV3API.Migrations
{
    /// <inheritdoc />
    public partial class UpdateJobHistoryTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Details",
                table: "JobHistory",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JobType",
                table: "JobHistory",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "JobHistory",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceName",
                table: "JobHistory",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Details",
                table: "JobHistory");

            migrationBuilder.DropColumn(
                name: "JobType",
                table: "JobHistory");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "JobHistory");

            migrationBuilder.DropColumn(
                name: "ReferenceName",
                table: "JobHistory");
        }
    }
}
