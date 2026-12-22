using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InfoFranChefen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ManagerNoteAcks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    NoteId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    AckAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagerNoteAcks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ManagerNoteImages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AuthorUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagerNoteImages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ManagerNotes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AuthorUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    BodyHtml = table.Column<string>(type: "TEXT", maxLength: 20000, nullable: false),
                    Level = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    TeamIds = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true),
                    RequireAck = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagerNotes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ManagerNoteAcks_NoteId_UserId",
                table: "ManagerNoteAcks",
                columns: new[] { "NoteId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManagerNotes_AuthorUserId_EndDate",
                table: "ManagerNotes",
                columns: new[] { "AuthorUserId", "EndDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ManagerNoteAcks");

            migrationBuilder.DropTable(
                name: "ManagerNoteImages");

            migrationBuilder.DropTable(
                name: "ManagerNotes");
        }
    }
}
