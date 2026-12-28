using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Tests;

/// <summary>Kompledig, Tjänstledig och Utbildning / kurs tas bort (v1.42.1): inlagd frånvaro blir Annan frånvaro och inget försvinner.</summary>
public class KompledigMigrationTests
{
    [Fact]
    public async Task Kompledig_blir_annan_franvaro_med_allt_kvar()
    {
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261224122031_BortaIdag");

        await db.Database.ExecuteSqlRawAsync("""
            PRAGMA foreign_keys = OFF;
            INSERT INTO "Absences" ("Id","ResourceId","Kind","StartDate","EndDate","HalfDayStart","HalfDayEnd","Label","Status","AutoApproved","CreatedAt","UpdatedAt")
            VALUES (1, 1, 'Kompledig', '2027-02-11', '2027-02-12', 0, 1, NULL, 'Godkand', 1, '2026-12-01', '2026-12-01'),
                   (2, 1, 'Kompledig', '2027-03-01', '2027-03-05', 0, 0, 'Efter releasen', 'Vantar', 0, '2026-12-01', '2026-12-01'),
                   (3, 1, 'Semester', '2027-07-05', '2027-07-30', 0, 0, NULL, 'Godkand', 0, '2026-12-01', '2026-12-01'),
                   (4, 1, 'Tjänstledig', '2027-09-01', '2027-10-29', 0, 0, NULL, 'Godkand', 0, '2026-12-01', '2026-12-01'),
                   (5, 1, 'Utbildning / kurs', '2027-11-15', '2027-11-16', 0, 0, 'Vue-kurs', 'Godkand', 1, '2026-12-01', '2026-12-01');
            """);
        await migrator.MigrateAsync();

        var rows = await db.Absences.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(["Annan frånvaro", "Annan frånvaro", "Semester", "Annan frånvaro", "Annan frånvaro"], rows.Select(r => r.Kind));
        Assert.Equal(["Kompledig", "Efter releasen", null, "Tjänstledig", "Vue-kurs"], rows.Select(r => r.Label));
        Assert.Equal(AbsenceStatus.Godkand, rows[0].Status);
        Assert.True(rows[0].HalfDayEnd);
        Assert.Equal(AbsenceStatus.Vantar, rows[1].Status);
        Assert.Equal(new DateOnly(2027, 2, 11), rows[0].StartDate);
    }
}
