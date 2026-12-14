using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class EndOfLife : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EndOfLifeLastResult",
                table: "Settings",
                type: "TEXT",
                maxLength: 20000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EndOfLifeLastRun",
                table: "Settings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndOfLifeLastRunBy",
                table: "Settings",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EolProduct",
                table: "ApplicationFields",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EolChangedAt",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EolIgnore",
                table: "ApplicationFieldOptions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EolPaused",
                table: "ApplicationFieldOptions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EolPreviousEndsOn",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EolProduct",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EolRelease",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EolSyncedAt",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EndOfLifeCache",
                columns: table => new
                {
                    Product = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Json = table.Column<string>(type: "TEXT", nullable: false),
                    FetchedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EndOfLifeCache", x => x.Product);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EndOfLifeCache");

            migrationBuilder.DropColumn(
                name: "EndOfLifeLastResult",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "EndOfLifeLastRun",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "EndOfLifeLastRunBy",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "EolProduct",
                table: "ApplicationFields");

            migrationBuilder.DropColumn(
                name: "EolChangedAt",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "EolIgnore",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "EolPaused",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "EolPreviousEndsOn",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "EolProduct",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "EolRelease",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "EolSyncedAt",
                table: "ApplicationFieldOptions");
        }
    }
}
