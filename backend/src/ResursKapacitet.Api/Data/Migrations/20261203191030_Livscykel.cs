using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Livscykel : Migration
    {
        /// <inheritdoc />
        // v1.9: livscykel och supportslut på listvärden och uppgraderingsuppdrag. Bara tillägg.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "UpgradeOptionId",
                table: "Assignments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lifecycle",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                // Befintliga värden blir Aktuell. Standardvärdet gör också att v1.8 kan lägga till värden.
                defaultValue: "Aktuell");

            migrationBuilder.AddColumn<DateOnly>(
                name: "SupportEndsOn",
                table: "ApplicationFieldOptions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_UpgradeOptionId",
                table: "Assignments",
                column: "UpgradeOptionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Assignments_ApplicationFieldOptions_UpgradeOptionId",
                table: "Assignments",
                column: "UpgradeOptionId",
                principalTable: "ApplicationFieldOptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assignments_ApplicationFieldOptions_UpgradeOptionId",
                table: "Assignments");

            migrationBuilder.DropIndex(
                name: "IX_Assignments_UpgradeOptionId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "UpgradeOptionId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "Lifecycle",
                table: "ApplicationFieldOptions");

            migrationBuilder.DropColumn(
                name: "SupportEndsOn",
                table: "ApplicationFieldOptions");
        }
    }
}
