using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

public class CapacityCalculatorTests
{
    private static readonly AppSettings Settings = new()
    {
        StandardCapacity = 160, PlanningCeilingPercent = 100, MonthFactors = "1,1,1,1,1,1,0.25,1,1,1,1,1",
    };

    [Fact]
    public void Uses_standard_capacity_employment_and_month_factor()
    {
        var r = new Resource { Id = 1, EmploymentPercent = 50 };
        var cap = CapacityCalculator.ForYear(r, Settings, 2026, []);
        Assert.Equal(80, cap[0]);
        Assert.Equal(20, cap[6]);
    }

    [Fact]
    public void Override_replaces_calculated_capacity()
    {
        var r = new Resource { Id = 1 };
        var cap = CapacityCalculator.ForYear(r, Settings, 2026,
            [new CapacityOverride { ResourceId = 1, Year = 2026, Month = 3, Hours = 12 }]);
        Assert.Equal(12, cap[2]);
        Assert.Equal(160, cap[3]);
    }

    [Fact]
    public void Capacity_is_zero_outside_employment_and_split_on_weekdays_when_it_starts_or_ends_mid_month()
    {
        var r = new Resource { Id = 1, StartDate = new DateOnly(2026, 3, 15), EndDate = new DateOnly(2026, 10, 1) };
        var cap = CapacityCalculator.ForYear(r, Settings, 2026, []);
        Assert.Equal(0, cap[1]);   // feb
        Assert.Equal(87, cap[2]);  // mars: 12 av 22 vardagar (från måndag 16 mars)
        Assert.Equal(160, cap[3]); // april
        Assert.Equal(7, cap[9]);   // okt: 1 av 22 vardagar
        Assert.Equal(0, cap[10]);  // nov
    }

    [Fact]
    public void Override_does_not_apply_outside_employment()
    {
        var r = new Resource { Id = 1, StartDate = new DateOnly(2026, 5, 1) };
        var cap = CapacityCalculator.ForYear(r, Settings, 2026,
            [new CapacityOverride { ResourceId = 1, Year = 2026, Month = 2, Hours = 40 }]);
        Assert.Equal(0, cap[1]);
    }

    [Fact]
    public void Without_periods_capacity_is_the_same_as_before()
    {
        var settings = new AppSettings(); // 160 h, 90 % planeringstak, juli 0,25, december 0,85
        foreach (var percent in new[] { 100, 85, 80, 75, 60, 50, 33, 0 })
        {
            var r = new Resource { Id = 1, EmploymentPercent = percent, CapacityPerMonth = 152 };
            var factors = settings.GetMonthFactors();
            var expected = Enumerable.Range(0, 12).Select(m => (int)Math.Round(
                152 * (percent / 100.0) * (settings.PlanningCeilingPercent / 100.0) * factors[m], MidpointRounding.AwayFromZero)).ToArray();
            Assert.Equal(expected, CapacityCalculator.ForYear(r, settings, 2027, []));
        }
    }
}

public class EmploymentTests
{
    private static readonly AppSettings Settings = new() { StandardCapacity = 160, PlanningCeilingPercent = 90, MonthFactors = "1,1,1,1,1,1,1,1,1,1,1,1" };

    private static EmploymentPeriod P(int resourceId, string start, string? end, int percent, string? note = null) => new()
    {
        ResourceId = resourceId, StartDate = DateOnly.Parse(start), EndDate = end is null ? null : DateOnly.Parse(end),
        Percent = percent, Note = note,
    };

    [Fact]
    public void Period_from_the_middle_of_a_month_is_weighted_on_weekdays()
    {
        // Exemplet i planen: 100 % och 75 % från måndag 15 mars 2027. Mars har 23 vardagar, 10 före den 15:e.
        var r = new Resource { Id = 1, EmploymentPeriods = [P(0, "2027-03-15", null, 75)] };
        var cap = CapacityCalculator.ForYear(r, Settings, 2027);
        Assert.Equal(144, cap[1]); // feb: ordinarie
        Assert.Equal(124, cap[2]); // mars: (10 × 100 + 13 × 75) / 23 ≈ 85,9 %
        Assert.Equal(108, cap[3]); // april: 75 %, tills vidare
        Assert.Equal(108, cap[11]);
    }

    [Fact]
    public void Ordinary_percent_applies_outside_the_periods()
    {
        var r = new Resource { Id = 7, EmploymentPercent = 80 };
        List<EmploymentPeriod> periods = [P(7, "2027-02-01", "2027-04-30", 50), P(7, "2027-09-01", "2027-09-30", 0), P(8, "2027-01-01", null, 10)];
        var cap = CapacityCalculator.ForYear(r, Settings, 2027, [], periods);
        Assert.Equal(115, cap[0]); // jan: 80 % (perioden för resurs 8 räknas inte)
        Assert.Equal(72, cap[1]);  // feb: 50 %
        Assert.Equal(72, cap[3]);  // april: 50 %
        Assert.Equal(115, cap[4]); // maj: 80 % igen
        Assert.Equal(0, cap[8]);   // september: tjänstledig
    }

    [Fact]
    public void Absence_in_hours_goes_before_the_period()
    {
        var r = new Resource { Id = 1, EmploymentPeriods = [P(0, "2027-01-01", null, 50)] };
        var cap = CapacityCalculator.ForYear(r, Settings, 2027,
            [new CapacityOverride { ResourceId = 1, Year = 2027, Month = 7, Hours = 20 }]);
        Assert.Equal(72, cap[5]);
        Assert.Equal(20, cap[6]);
    }

    [Fact]
    public void Percent_on_a_day_and_text()
    {
        List<EmploymentPeriod> periods = [P(1, "2027-03-15", "2027-08-31", 75, "Föräldraledig")];
        Assert.Equal(100, Employment.PercentOn(100, periods, new DateOnly(2027, 3, 14)));
        Assert.Equal(75, Employment.PercentOn(100, periods, new DateOnly(2027, 3, 15)));
        Assert.Equal(75, Employment.PercentOn(100, periods, new DateOnly(2027, 8, 31)));
        Assert.Equal(100, Employment.PercentOn(100, periods, new DateOnly(2027, 9, 1)));
        Assert.Equal("75 % 2027-03-15 – 2027-08-31", Employment.Text(periods[0]));
        Assert.Equal("80 % 2027-01-01 – tills vidare", Employment.Text(P(1, "2027-01-01", null, 80)));
    }

    [Theory]
    [InlineData("2027-01-01", null, 101, "0–100 %")]
    [InlineData("2027-01-01", null, -1, "0–100 %")]
    [InlineData("2027-05-01", "2027-04-30", 50, "slutar före den börjar")]
    [InlineData(null, null, 50, "från-datum")]
    public void Parse_rejects_invalid_periods(string? start, string? end, int percent, string message)
    {
        var input = new[] { new EmploymentPeriodRequest(start is null ? null : DateOnly.Parse(start), end is null ? null : DateOnly.Parse(end), percent, null) };
        Assert.Contains(message, Employment.Parse(input, out _));
    }

    [Fact]
    public void Parse_rejects_overlap_and_sorts_and_cleans()
    {
        Assert.Contains("överlappar", Employment.Parse([
            new(new DateOnly(2027, 1, 1), null, 80, null),
            new(new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 30), 50, null)], out _));
        Assert.Contains("överlappar", Employment.Parse([
            new(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31), 80, null),
            new(new DateOnly(2027, 3, 31), new DateOnly(2027, 6, 30), 50, null)], out _));

        Assert.Null(Employment.Parse([
            new(new DateOnly(2027, 6, 1), null, 80, "  Tillbaka   på 80 % "),
            new(new DateOnly(2027, 1, 1), new DateOnly(2027, 5, 31), 50, " ")], out var periods));
        Assert.Equal([new DateOnly(2027, 1, 1), new DateOnly(2027, 6, 1)], periods.Select(p => p.StartDate).ToArray());
        Assert.Null(periods[0].Note);
        Assert.Equal("Tillbaka på 80 %", periods[1].Note);
    }

    [Fact]
    public void Describe_lists_added_changed_and_removed_periods_without_the_note()
    {
        List<EmploymentPeriod> old = [P(1, "2027-01-01", "2027-02-28", 50, "Sjukskriven"), P(1, "2027-06-01", null, 80)];
        List<EmploymentPeriod> next = [P(1, "2027-06-01", null, 75), P(1, "2027-09-01", "2027-09-30", 0, "Tjänstledig")];
        var text = Employment.Describe(old, next);
        Assert.Equal("80 % 2027-06-01 – tills vidare → 75 % 2027-06-01 – tills vidare, " +
                     "0 % 2027-09-01 – 2027-09-30 lades till, 50 % 2027-01-01 – 2027-02-28 togs bort", text);
        Assert.DoesNotContain("Sjukskriven", text);
        Assert.Null(Employment.Describe(next, next));
        Assert.Equal("anteckningen för 75 % 2027-06-01 – tills vidare ändrades",
            Employment.Describe([P(1, "2027-06-01", null, 75)], [P(1, "2027-06-01", null, 75, "Ny")]));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(80, 160, 50)]
    [InlineData(10, 0, 999)]
    public void Utilization(int allocated, int capacity, int expected) =>
        Assert.Equal(expected, CapacityCalculator.UtilizationPercent(allocated, capacity));
}

public class PlanningImportTests
{
    [Fact]
    public void Parses_excel_paste_with_header_and_offset_columns()
    {
        var text = "\t\tResurs\tTillhörighet\tUppdrag\tFörvaltningobjekt/Projekt\tJAN\tFEB\tMAR\tAPR\tMAJ\tJUN\tJUL\tAUG\tSEP\tOKT\tNOV\tDEC\n" +
                   "\n" +
                   "\t\tKalle Anka\tTeam 1\tUppdragX\tOmråde A\t100\t100\t100\t100\t100\t50\t\t75\t75\t75\t75\t75\n" +
                   "\t\tJoe Doe\tTeam 2\tUppdragZ\tOmråde B\t20\t20\t20\t20\t20\t20\t\t\t\t\t\t\n";
        var result = PlanningImport.Parse(text);
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal("Kalle Anka", result.Rows[0].Resource);
        Assert.Equal("Område A", result.Rows[0].Object);
        Assert.Equal([100, 100, 100, 100, 100, 50, 0, 75, 75, 75, 75, 75], result.Rows[0].Hours);
        Assert.Equal(120, result.Rows[1].Hours.Sum());
    }

    [Fact]
    public void Parses_semicolon_csv_without_header()
    {
        var result = PlanningImport.Parse("Anna;Team 1;Uppdrag \"A\";Obj;1,5;2\n");
        Assert.Single(result.Rows);
        Assert.Equal(2, result.Rows[0].Hours[0]); // 1,5 avrundas till 2
    }

    [Fact]
    public void Reports_invalid_numbers()
    {
        var result = PlanningImport.Parse("Resurs;Team;Uppdrag;Objekt;JAN\nAnna;T;U;O;abc\n");
        Assert.Empty(result.Rows);
        Assert.Contains(result.Errors, e => e.Contains("abc"));
    }

    [Fact]
    public void Csv_escape_quotes_values_with_delimiters()
    {
        Assert.Equal("\"a;b\"", PlanningImport.CsvEscape("a;b"));
        Assert.Equal("plain", PlanningImport.CsvEscape("plain"));
    }
}

public class ChangeLogTests
{
    [Fact]
    public void Diff_lists_only_changed_fields()
    {
        var diff = ChangeLog.Diff(("Namn", "A", "B"), ("Team", "X", "X"), ("Aktiv", true, false));
        Assert.Equal("Namn: A → B, Aktiv: ja → nej", diff);
    }
}

public class WritableCheckTests
{
    [Fact]
    public void Accepts_a_writable_data_dir_and_database()
    {
        var dir = Directory.CreateTempSubdirectory("rk-skriv-").FullName;
        try
        {
            var db = Path.Combine(dir, "resurs.db");
            File.WriteAllText(db, "");
            Assert.Null(DatabaseMaintenance.CheckWritable(dir, db));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Reports_a_database_file_the_app_cannot_write()
    {
        if (Environment.UserName == "root") return; // root får skriva i allt – testet säger bara något som vanlig användare
        var dir = Directory.CreateTempSubdirectory("rk-skriv-").FullName;
        try
        {
            var db = Path.Combine(dir, "resurs.db");
            File.WriteAllText(db, "");
            File.SetUnixFileMode(db, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            var error = DatabaseMaintenance.CheckWritable(dir, db);
            Assert.NotNull(error);
            Assert.Contains("får inte skriva", error);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

public class BackupTests
{
    private static async Task Exec(Microsoft.Data.Sqlite.SqliteConnection c, string sql)
    {
        await using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Packs_a_whole_database_and_the_keys_while_the_app_is_writing()
    {
        var root = Directory.CreateTempSubdirectory("rk-backup-").FullName;
        try
        {
            var data = Path.Combine(root, "data");
            Directory.CreateDirectory(Path.Combine(data, "keys"));
            Directory.CreateDirectory(Path.Combine(data, "backups"));
            File.WriteAllText(Path.Combine(data, "keys", "key-1.xml"), "<key/>");
            File.WriteAllText(Path.Combine(data, "backups", "resurs-fore-x.db"), "gammal");
            var db = Path.Combine(data, "resurs.db");

            // Appen: en öppen anslutning i WAL-läge där de senaste raderna bara finns i WAL-filen.
            await using var app = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=False");
            await app.OpenAsync();
            await Exec(app, "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; CREATE TABLE t(x INTEGER);");
            for (var i = 0; i < 50; i++) await Exec(app, $"INSERT INTO t VALUES({i})");
            Assert.True(new FileInfo(db + "-wal").Length > 0);

            var r = await DatabaseBackup.CreateAsync(data, Path.Combine(root, "out"), new DateTime(2026, 12, 23, 10, 0, 0));
            Assert.EndsWith("resurs-20261223-100000.tgz", r.File);

            // Återställ som i README: packa upp i en tom katalog.
            var restored = Path.Combine(root, "restored");
            Directory.CreateDirectory(restored);
            await using (var gz = new System.IO.Compression.GZipStream(File.OpenRead(r.File), System.IO.Compression.CompressionMode.Decompress))
                await System.Formats.Tar.TarFile.ExtractToDirectoryAsync(gz, restored, overwriteFiles: true);
            Assert.True(File.Exists(Path.Combine(restored, "keys", "key-1.xml")));
            Assert.False(Directory.Exists(Path.Combine(restored, "backups")));
            Assert.False(File.Exists(Path.Combine(restored, "resurs.db-wal")));

            var copy = Path.Combine(restored, "resurs.db");
            await DatabaseBackup.CheckAsync(copy);
            await using var check = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={copy};Pooling=False");
            await check.OpenAsync();
            await using var cmd = check.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM t";
            Assert.Equal(50L, (long)(await cmd.ExecuteScalarAsync())!);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Leaves_no_extra_files_in_the_data_dir_when_the_app_is_stopped()
    {
        var root = Directory.CreateTempSubdirectory("rk-backup-").FullName;
        try
        {
            var data = Path.Combine(root, "data");
            Directory.CreateDirectory(data);
            var db = Path.Combine(data, "resurs.db");
            await using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=False"))
            {
                await c.OpenAsync();
                await Exec(c, "PRAGMA journal_mode=WAL; CREATE TABLE t(x INTEGER); INSERT INTO t VALUES(1);");
            }
            await DatabaseBackup.CreateAsync(data, Path.Combine(root, "out"), DateTime.Now);
            Assert.Equal(["resurs.db"], Directory.GetFiles(data).Select(Path.GetFileName));
            Assert.Single(Directory.GetFiles(Path.Combine(root, "out")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Refuses_when_there_is_no_database()
    {
        var root = Directory.CreateTempSubdirectory("rk-backup-").FullName;
        try
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                DatabaseBackup.CreateAsync(root, Path.Combine(root, "out"), DateTime.Now));
            Assert.Contains("ingen databas", ex.Message);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
