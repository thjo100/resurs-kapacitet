using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Kompetensmatris : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompetencyLevels",
                table: "Settings",
                type: "TEXT",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompetencyTypes",
                table: "Settings",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CompetencyNodes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ParentId = table.Column<int>(type: "INTEGER", nullable: true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Priority = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    DescriptionHtml = table.Column<string>(type: "TEXT", maxLength: 20000, nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsKeyCompetency = table.Column<bool>(type: "INTEGER", nullable: false),
                    CompetencyType = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    FocusAreaId = table.Column<int>(type: "INTEGER", nullable: true),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyNodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompetencyNodes_CompetencyNodes_ParentId",
                        column: x => x.ParentId,
                        principalTable: "CompetencyNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CompetencyNodes_FocusAreas_FocusAreaId",
                        column: x => x.FocusAreaId,
                        principalTable: "FocusAreas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "CompetencyNodeLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    NodeId = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Url = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyNodeLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompetencyNodeLinks_CompetencyNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "CompetencyNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompetencyNodeSkills",
                columns: table => new
                {
                    NodeId = table.Column<int>(type: "INTEGER", nullable: false),
                    SkillId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyNodeSkills", x => new { x.NodeId, x.SkillId });
                    table.ForeignKey(
                        name: "FK_CompetencyNodeSkills_CompetencyNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "CompetencyNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CompetencyNodeSkills_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Courses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    NodeId = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Start = table.Column<DateTime>(type: "TEXT", nullable: false),
                    End = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Url = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    TeacherName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    TeacherResourceId = table.Column<int>(type: "INTEGER", nullable: true),
                    Description = table.Column<string>(type: "TEXT", maxLength: 10000, nullable: true),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Courses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Courses_CompetencyNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "CompetencyNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Courses_Resources_TeacherResourceId",
                        column: x => x.TeacherResourceId,
                        principalTable: "Resources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyNodeLinks_NodeId",
                table: "CompetencyNodeLinks",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyNodes_ExternalId",
                table: "CompetencyNodes",
                column: "ExternalId");

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyNodes_FocusAreaId",
                table: "CompetencyNodes",
                column: "FocusAreaId");

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyNodes_ParentId_SortOrder",
                table: "CompetencyNodes",
                columns: new[] { "ParentId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyNodeSkills_SkillId",
                table: "CompetencyNodeSkills",
                column: "SkillId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_ExternalId",
                table: "Courses",
                column: "ExternalId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_NodeId",
                table: "Courses",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_Start",
                table: "Courses",
                column: "Start");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_TeacherResourceId",
                table: "Courses",
                column: "TeacherResourceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompetencyNodeLinks");

            migrationBuilder.DropTable(
                name: "CompetencyNodeSkills");

            migrationBuilder.DropTable(
                name: "Courses");

            migrationBuilder.DropTable(
                name: "CompetencyNodes");

            migrationBuilder.DropColumn(
                name: "CompetencyLevels",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "CompetencyTypes",
                table: "Settings");
        }
    }
}
