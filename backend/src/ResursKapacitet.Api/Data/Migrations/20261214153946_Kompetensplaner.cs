using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Kompetensplaner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompetencyPeriods",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    OpensOn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    InstructionsHtml = table.Column<string>(type: "TEXT", maxLength: 20000, nullable: true),
                    RecommendedMoves = table.Column<int>(type: "INTEGER", nullable: false),
                    DefaultFollowUpOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ResourceTypes = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    TeamIds = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyPeriods", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CompetencyPlans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ResourceId = table.Column<int>(type: "INTEGER", nullable: false),
                    PeriodId = table.Column<int>(type: "INTEGER", nullable: false),
                    TreeId = table.Column<int>(type: "INTEGER", nullable: true),
                    OtherRoleTreeId = table.Column<int>(type: "INTEGER", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReviewedBy = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    ReviewNotesHtml = table.Column<string>(type: "TEXT", maxLength: 20000, nullable: true),
                    GoalNow = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    GoalTomorrow = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    GoalFuture = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    TargetRole = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    TeachWillingness = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    TeachComment = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    WishComments = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedBy = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompetencyPlans_CompetencyPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "CompetencyPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CompetencyPlans_Resources_ResourceId",
                        column: x => x.ResourceId,
                        principalTable: "Resources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompetencyPlanRows",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PlanId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    NodeId = table.Column<int>(type: "INTEGER", nullable: true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Group = table.Column<string>(type: "TEXT", maxLength: 220, nullable: false),
                    Current = table.Column<int>(type: "INTEGER", nullable: true),
                    Target = table.Column<int>(type: "INTEGER", nullable: true),
                    PreviousCurrent = table.Column<int>(type: "INTEGER", nullable: true),
                    PreviousTarget = table.Column<int>(type: "INTEGER", nullable: true),
                    HowText = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Hindrance = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    HindranceText = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    FollowUpOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    MoveStatus = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyPlanRows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompetencyPlanRows_CompetencyNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "CompetencyNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CompetencyPlanRows_CompetencyPlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "CompetencyPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompetencyPlanWishes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PlanId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    NodeId = table.Column<int>(type: "INTEGER", nullable: true),
                    SkillId = table.Column<int>(type: "INTEGER", nullable: true),
                    ApplicationId = table.Column<int>(type: "INTEGER", nullable: true),
                    Text = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    StillRelevant = table.Column<bool>(type: "INTEGER", nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyPlanWishes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompetencyPlanWishes_CompetencyPlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "CompetencyPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompetencyFollowUps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RowId = table.Column<int>(type: "INTEGER", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    AuthorName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    StatusAfter = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetencyFollowUps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompetencyFollowUps_CompetencyPlanRows_RowId",
                        column: x => x.RowId,
                        principalTable: "CompetencyPlanRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PrivateNotes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ResourceId = table.Column<int>(type: "INTEGER", nullable: false),
                    RowId = table.Column<int>(type: "INTEGER", nullable: true),
                    Text = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrivateNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrivateNotes_CompetencyPlanRows_RowId",
                        column: x => x.RowId,
                        principalTable: "CompetencyPlanRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PrivateNotes_Resources_ResourceId",
                        column: x => x.ResourceId,
                        principalTable: "Resources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyFollowUps_RowId",
                table: "CompetencyFollowUps",
                column: "RowId");

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyPlanRows_NodeId",
                table: "CompetencyPlanRows",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyPlanRows_PlanId_SortOrder",
                table: "CompetencyPlanRows",
                columns: new[] { "PlanId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyPlans_PeriodId",
                table: "CompetencyPlans",
                column: "PeriodId");

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyPlans_ResourceId_PeriodId",
                table: "CompetencyPlans",
                columns: new[] { "ResourceId", "PeriodId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CompetencyPlanWishes_PlanId",
                table: "CompetencyPlanWishes",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_PrivateNotes_ResourceId",
                table: "PrivateNotes",
                column: "ResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_PrivateNotes_RowId",
                table: "PrivateNotes",
                column: "RowId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompetencyFollowUps");

            migrationBuilder.DropTable(
                name: "CompetencyPlanWishes");

            migrationBuilder.DropTable(
                name: "PrivateNotes");

            migrationBuilder.DropTable(
                name: "CompetencyPlanRows");

            migrationBuilder.DropTable(
                name: "CompetencyPlans");

            migrationBuilder.DropTable(
                name: "CompetencyPeriods");
        }
    }
}
