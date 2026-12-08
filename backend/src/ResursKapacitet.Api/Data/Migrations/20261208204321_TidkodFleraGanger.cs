using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <summary>
    /// En tidkod kan finnas flera gånger på samma uppdrag med olika benämning (v1.14.1). Indexet på koderna finns
    /// kvar men är inte unikt längre; reglerna kontrolleras i Services/TimeCodes.cs. Förra versionen fungerar
    /// fortfarande mot databasen, den behöver inte det unika indexet.
    /// </summary>
    public partial class TidkodFleraGanger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssignmentTimeCodes_ProjKod_VhtKod_SpecKod",
                table: "AssignmentTimeCodes");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentTimeCodes_ProjKod_VhtKod_SpecKod",
                table: "AssignmentTimeCodes",
                columns: new[] { "ProjKod", "VhtKod", "SpecKod" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssignmentTimeCodes_ProjKod_VhtKod_SpecKod",
                table: "AssignmentTimeCodes");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentTimeCodes_ProjKod_VhtKod_SpecKod",
                table: "AssignmentTimeCodes",
                columns: new[] { "ProjKod", "VhtKod", "SpecKod" },
                unique: true);
        }
    }
}
