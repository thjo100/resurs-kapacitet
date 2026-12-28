using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResursKapacitet.Api.Data.Migrations
{
    /// <summary>
    /// Typerna Kompledig, Tjänstledig och Utbildning / kurs tas bort (v1.42.1). Inlagd frånvaro av de typerna blir Annan frånvaro med datum,
    /// status och godkännanden kvar. Saknar den benämning får den typens namn som benämning, så att det syns vad den var. Förra versionen känner också
    /// till Annan frånvaro, så det går att gå tillbaka.
    /// </summary>
    public partial class KompledigBlirAnnanFranvaro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Absences"
                SET "Label" = CASE WHEN "Label" IS NULL OR trim("Label") = '' THEN "Kind" ELSE "Label" END,
                    "Kind" = 'Annan frånvaro'
                WHERE "Kind" IN ('Kompledig', 'Tjänstledig', 'Utbildning / kurs');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Går inte att skilja från annan frånvaro i efterhand, så den ligger kvar som Annan frånvaro.
        }
    }
}
