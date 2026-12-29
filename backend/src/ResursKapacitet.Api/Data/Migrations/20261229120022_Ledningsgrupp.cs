using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Ledningsgrupp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LeadershipActions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    MeetingId = table.Column<int>(type: "INTEGER", nullable: false),
                    ItemId = table.Column<int>(type: "INTEGER", nullable: true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    AssigneeUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    DoneAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipActions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeadershipDecisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    MeetingId = table.Column<int>(type: "INTEGER", nullable: false),
                    ItemId = table.Column<int>(type: "INTEGER", nullable: true),
                    Text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipDecisions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeadershipDismissals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    Key = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Fingerprint = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    DismissedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipDismissals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeadershipGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    OwnerUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    MeetingWeekday = table.Column<int>(type: "INTEGER", nullable: false),
                    StartTime = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    EndTime = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    MeetingUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    SkipHolidays = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeadlineDaysBefore = table.Column<int>(type: "INTEGER", nullable: false),
                    DeadlineTime = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    ReminderEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReminderDaysBefore = table.Column<int>(type: "INTEGER", nullable: false),
                    ReminderTime = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    ReminderOnlyMissing = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReminderOpenActions = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReminderText = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    SuggestOverPercent = table.Column<int>(type: "INTEGER", nullable: false),
                    SuggestMissingHours = table.Column<bool>(type: "INTEGER", nullable: false),
                    SuggestAbsencePercent = table.Column<int>(type: "INTEGER", nullable: false),
                    SuggestEolMonths = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeadershipItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    MeetingId = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Background = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 10000, nullable: true),
                    Minutes = table.Column<int>(type: "INTEGER", nullable: true),
                    LinkType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    LinkId = table.Column<int>(type: "INTEGER", nullable: true),
                    SubmittedByUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Private = table.Column<bool>(type: "INTEGER", nullable: false),
                    SuggestionKey = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    CarryCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipItems", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeadershipMeetings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    StartTime = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    EndTime = table.Column<string>(type: "TEXT", maxLength: 5, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Snapshot = table.Column<string>(type: "TEXT", nullable: true),
                    CurrentItemId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipMeetings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeadershipMembers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    AddedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadershipMembers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeadershipActions_AssigneeUserId",
                table: "LeadershipActions",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LeadershipDecisions_MeetingId",
                table: "LeadershipDecisions",
                column: "MeetingId");

            migrationBuilder.CreateIndex(
                name: "IX_LeadershipDismissals_GroupId_Key",
                table: "LeadershipDismissals",
                columns: new[] { "GroupId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeadershipItems_MeetingId",
                table: "LeadershipItems",
                column: "MeetingId");

            migrationBuilder.CreateIndex(
                name: "IX_LeadershipMeetings_GroupId_Date",
                table: "LeadershipMeetings",
                columns: new[] { "GroupId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_LeadershipMembers_GroupId_UserId",
                table: "LeadershipMembers",
                columns: new[] { "GroupId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeadershipActions");

            migrationBuilder.DropTable(
                name: "LeadershipDecisions");

            migrationBuilder.DropTable(
                name: "LeadershipDismissals");

            migrationBuilder.DropTable(
                name: "LeadershipGroups");

            migrationBuilder.DropTable(
                name: "LeadershipItems");

            migrationBuilder.DropTable(
                name: "LeadershipMeetings");

            migrationBuilder.DropTable(
                name: "LeadershipMembers");
        }
    }
}
