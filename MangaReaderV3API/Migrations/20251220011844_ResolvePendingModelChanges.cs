using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaReaderV3API.Migrations
{
    /// <inheritdoc />
    public partial class ResolvePendingModelChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApiProcessingError",
                table: "Mangas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ApiProcessingFailed",
                table: "Mangas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ApiSource",
                table: "Mangas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsApiProcessed",
                table: "Mangas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastApiProcessed",
                table: "Mangas",
                type: "timestamp with time zone",
                nullable: true,
                defaultValueSql: "CURRENT_TIMESTAMP");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApiProcessingError",
                table: "Mangas");

            migrationBuilder.DropColumn(
                name: "ApiProcessingFailed",
                table: "Mangas");

            migrationBuilder.DropColumn(
                name: "ApiSource",
                table: "Mangas");

            migrationBuilder.DropColumn(
                name: "IsApiProcessed",
                table: "Mangas");

            migrationBuilder.DropColumn(
                name: "LastApiProcessed",
                table: "Mangas");
        }
    }
}