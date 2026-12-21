using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnsvarigPaObjekt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ResponsibleResourceId",
                table: "WorkObjects",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResponsibleTeamId",
                table: "WorkObjects",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkObjects_ResponsibleResourceId",
                table: "WorkObjects",
                column: "ResponsibleResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkObjects_ResponsibleTeamId",
                table: "WorkObjects",
                column: "ResponsibleTeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_WorkObjects_Resources_ResponsibleResourceId",
                table: "WorkObjects",
                column: "ResponsibleResourceId",
                principalTable: "Resources",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkObjects_Teams_ResponsibleTeamId",
                table: "WorkObjects",
                column: "ResponsibleTeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkObjects_Resources_ResponsibleResourceId",
                table: "WorkObjects");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkObjects_Teams_ResponsibleTeamId",
                table: "WorkObjects");

            migrationBuilder.DropIndex(
                name: "IX_WorkObjects_ResponsibleResourceId",
                table: "WorkObjects");

            migrationBuilder.DropIndex(
                name: "IX_WorkObjects_ResponsibleTeamId",
                table: "WorkObjects");

            migrationBuilder.DropColumn(
                name: "ResponsibleResourceId",
                table: "WorkObjects");

            migrationBuilder.DropColumn(
                name: "ResponsibleTeamId",
                table: "WorkObjects");
        }
    }
}
