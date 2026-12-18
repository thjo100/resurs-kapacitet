using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FleraVarden : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Multiple",
                table: "ApplicationFields",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // Ramverk får flera värden från början (v1.31), t.ex. ett NuGet-paket som byggs för .NET 8, 9 och 10.
            // Befintliga värden är ett värde var och följer med som de är.
            migrationBuilder.Sql("UPDATE ApplicationFields SET Multiple = 1 WHERE Name = 'Ramverk' AND Type = 'Lista'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Multiple",
                table: "ApplicationFields");
        }
    }
}
