using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Fast klocka i UTC för tester.</summary>
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>En riktig (migrerad) SQLite-databas i en tillfällig katalog.</summary>
internal sealed class TempDatabase : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "rk-backup-" + Guid.NewGuid().ToString("N"));
    public string DataDir => Path.Combine(Dir, "data");
    public string BackupDir => Path.Combine(Dir, "backups");
    public string DbPath => Path.Combine(DataDir, "resurs.db");

    public TempDatabase()
    {
        Directory.CreateDirectory(DataDir);
        using var db = Context();
        db.Database.Migrate();
    }

    public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString()).Options);

    public BackupService Service(TimeProvider? time = null, BackupOptions? options = null) =>
        new(options ?? new BackupOptions(BackupDir, true, new TimeOnly(2, 0), 14, 8, 12), DbPath,
            time ?? new FixedTime(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero)));

    public IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["DATA_DIR"] = DataDir, ["BACKUP_DIR"] = BackupDir,
    }).Build();

    public int TeamCount()
    {
        using var db = Context();
        return db.Teams.Count();
    }

    public void AddTeam(string name)
    {
        using var db = Context();
        db.Teams.Add(new Team { Name = name });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, true); } catch { /* ignoreras */ }
    }
}

public class BackupServiceTests
{
    [Fact]
    public async Task Creates_verified_backup_with_type_in_name()
    {
        using var t = new TempDatabase();
        t.AddTeam("Team A");
        var file = await t.Service().CreateAsync(BackupTypes.Manual, "anna svensson");

        Assert.Equal("resurs-20261201-020000-manuell-anna-svensson.db", file.Name);
        Assert.Equal(BackupTypes.Manual, file.Type);
        Assert.True(File.Exists(file.Path));
        Assert.Empty(Directory.GetFiles(t.BackupDir, "*.tmp"));
        var check = await BackupService.VerifyAsync(file.Path);
        Assert.True(check.Ok, check.Message);
        Assert.NotNull(check.LastMigration);
    }

    [Fact]
    public async Task Two_backups_in_the_same_second_get_unique_names()
    {
        using var t = new TempDatabase();
        var s = t.Service();
        var a = await s.CreateAsync(BackupTypes.Manual);
        var b = await s.CreateAsync(BackupTypes.Manual);
        Assert.NotEqual(a.Name, b.Name);
        Assert.Equal(2, s.List().Count);
    }

    [Fact]
    public async Task Verify_rejects_files_that_are_not_app_databases()
    {
        using var t = new TempDatabase();
        var junk = Path.Combine(t.Dir, "junk.db");
        await File.WriteAllTextAsync(junk, "inte en databas");
        Assert.False((await BackupService.VerifyAsync(junk)).Ok);
        Assert.False((await BackupService.VerifyAsync(Path.Combine(t.Dir, "saknas.db"))).Ok);
    }

    [Fact]
    public void Prune_keeps_newest_per_day_week_and_month_for_nightly_and_20_of_other_types()
    {
        using var t = new TempDatabase();
        Directory.CreateDirectory(t.BackupDir);
        var start = new DateTime(2026, 12, 1, 2, 0, 0);
        // 400 nattliga kopior, en per dag bakåt i tiden, plus 25 manuella och en okänd fil.
        for (var i = 0; i < 400; i++)
            File.WriteAllText(Path.Combine(t.BackupDir, $"resurs-{start.AddDays(-i):yyyyMMdd-HHmmss}-nattlig.db"), "");
        for (var i = 0; i < 25; i++)
            File.WriteAllText(Path.Combine(t.BackupDir, $"resurs-{start.AddHours(-i):yyyyMMdd-HHmmss}-manuell.db"), "");
        File.WriteAllText(Path.Combine(t.BackupDir, "min-egen-kopia.db"), "");

        var s = t.Service(options: new BackupOptions(t.BackupDir, true, new TimeOnly(2, 0), 14, 8, 12));
        s.Prune();
        var left = s.List();
        var nightly = left.Where(f => f.Type == BackupTypes.Nightly).ToList();

        // De 14 senaste dagarna finns kvar.
        for (var i = 0; i < 14; i++)
            Assert.Contains(nightly, f => f.Created.Date == start.AddDays(-i).Date);
        // En per vecka för 8 veckor och en per månad för 12 månader – totalt klart färre än 14 + 8 + 12.
        Assert.InRange(nightly.Count, 14 + 5, 14 + 8 + 12);
        Assert.Equal(12, nightly.Select(f => f.Created.ToString("yyyy-MM")).Distinct().Count());
        Assert.DoesNotContain(nightly, f => f.Created < start.AddMonths(-12));
        Assert.Equal(20, left.Count(f => f.Type == BackupTypes.Manual));
        Assert.True(File.Exists(Path.Combine(t.BackupDir, "min-egen-kopia.db")));
    }

    [Fact]
    public void Recognizes_backups_from_older_versions()
    {
        using var t = new TempDatabase();
        Directory.CreateDirectory(t.BackupDir);
        File.WriteAllText(Path.Combine(t.BackupDir, "resurs-20261127-142009-fore-20261127142009_Initial.db"), "");
        var f = Assert.Single(t.Service().List());
        Assert.Equal(BackupTypes.BeforeMigration, f.Type);
        Assert.Equal("20261127142009_Initial", f.Label);
    }

    [Theory]
    [InlineData("resurs-20261201-020000-nattlig.db", true)]
    [InlineData("../resurs.db", false)]
    [InlineData("resurs-20261201-020000-nattlig.db/../../x.db", false)]
    [InlineData("resurs.db", false)]
    public void Validates_backup_names(string name, bool valid) => Assert.Equal(valid, BackupService.IsValidName(name));

    [Fact]
    public void Nightly_schedule_waits_until_next_occurrence()
    {
        var at = new TimeOnly(2, 0);
        Assert.Equal(TimeSpan.FromHours(1), NightlyBackupWorker.DelayUntilNext(new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero), at));
        Assert.Equal(TimeSpan.FromHours(23), NightlyBackupWorker.DelayUntilNext(new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero), at));
        Assert.Equal(TimeSpan.FromHours(24), NightlyBackupWorker.DelayUntilNext(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero), at));
    }
}

public class RestoreAndCliTests
{
    private static async Task<(int Code, string Out, string Err)> Cli(TempDatabase t, params string[] args)
    {
        var o = new StringWriter();
        var e = new StringWriter();
        var code = await Api.Services.Cli.RunAsync(args, t.Config(), o, e);
        return (code, o.ToString(), e.ToString());
    }

    [Fact]
    public async Task Backup_and_restore_round_trip_keeps_the_replaced_database()
    {
        using var t = new TempDatabase();
        t.AddTeam("Före");

        var (code, output, _) = await Cli(t, "--backup", BackupTypes.BeforeUpgrade, "1.4.0-till-1.5.0");
        Assert.Equal(0, code);
        var backupPath = output.Trim();
        Assert.True(File.Exists(backupPath));

        t.AddTeam("Efter");
        Assert.Equal(2, t.TeamCount());

        (code, output, var err) = await Cli(t, "--restore", Path.GetFileName(backupPath), BackupTypes.Failed);
        Assert.True(code == 0, err);
        Assert.Equal(1, t.TeamCount());

        // Databasen som ersattes finns kvar som kopia av typen "misslyckad" – och innehåller båda teamen.
        var saved = Directory.GetFiles(t.BackupDir, "*-misslyckad-*.db").Single();
        await using (var conn = new SqliteConnection($"Data Source={saved};Mode=ReadOnly;Pooling=False"))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Teams";
            Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        using var db = t.Context();
        Assert.Contains(db.ChangeLog, c => c.EntityType == "Databas" && c.Action == "Återställd");
    }

    [Fact]
    public async Task Restore_is_refused_while_the_app_holds_the_data_dir()
    {
        using var t = new TempDatabase();
        var (_, output, _) = await Cli(t, "--backup");
        using (DataDirLock.TryAcquire(t.DataDir))
        {
            var (code, _, err) = await Cli(t, "--restore", output.Trim());
            Assert.Equal(1, code);
            Assert.Contains("kör fortfarande", err);
        }
        Assert.Equal(0, (await Cli(t, "--restore", output.Trim())).Code);
    }

    [Fact]
    public async Task Restore_refuses_a_broken_file_and_leaves_the_database_alone()
    {
        using var t = new TempDatabase();
        t.AddTeam("Kvar");
        var junk = Path.Combine(t.Dir, "trasig.db");
        await File.WriteAllTextAsync(junk, "inte en databas");

        var (code, _, err) = await Cli(t, "--restore", junk);
        Assert.Equal(1, code);
        Assert.Contains("går inte att återställa", err);
        Assert.Equal(1, t.TeamCount());
    }

    [Fact]
    public async Task Verify_and_list_commands()
    {
        using var t = new TempDatabase();
        var (_, output, _) = await Cli(t, "--backup", BackupTypes.Manual);
        var (code, verify, _) = await Cli(t, "--verify", output.Trim());
        Assert.Equal(0, code);
        Assert.StartsWith("OK ", verify);
        var (_, list, _) = await Cli(t, "--list-backups");
        Assert.Contains(Path.GetFileName(output.Trim()), list);
        Assert.Equal(1, (await Cli(t, "--backup", "påhittad-typ")).Code);
    }

    [Fact]
    public void Data_dir_lock_is_exclusive()
    {
        using var t = new TempDatabase();
        using (var first = DataDirLock.TryAcquire(t.DataDir))
        {
            Assert.NotNull(first);
            Assert.Null(DataDirLock.TryAcquire(t.DataDir));
        }
        using var again = DataDirLock.TryAcquire(t.DataDir);
        Assert.NotNull(again);
    }
}

public class SchemaGuardTests
{
    [Fact]
    public async Task Refuses_database_from_a_newer_version_unless_allowed()
    {
        using var t = new TempDatabase();
        await using (var db = t.Context())
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('29991231000000_Framtid', '10.0.0')");

        await using (var db = t.Context())
        {
            var ex = await Assert.ThrowsAsync<NewerSchemaException>(() =>
                DatabaseMaintenance.MigrateWithBackupAsync(db, t.Service(), false, NullLogger.Instance));
            Assert.Contains("29991231000000_Framtid", ex.Message);
            await DatabaseMaintenance.MigrateWithBackupAsync(db, t.Service(), true, NullLogger.Instance);
        }
    }
}

public class BackupApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> AdminClient()
    {
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "hemligt1" })).EnsureSuccessStatusCode();
        return c;
    }

    [Fact]
    public async Task Only_admin_can_see_and_take_backups()
    {
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/admin/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsync("/api/admin/backups", null)).StatusCode);

        var planner = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await planner.PostAsJsonAsync("/api/auth/login", new { userName = "planerare", password = "planerare" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync("/api/admin/backups")).StatusCode);
    }

    [Fact]
    public async Task Admin_takes_lists_and_downloads_backups()
    {
        var c = await AdminClient();
        var created = await (await c.PostAsync("/api/admin/backups", null)).Content.ReadFromJsonAsync<JsonElement>();
        var name = created.GetProperty("name").GetString()!;
        Assert.StartsWith("resurs-", name);
        Assert.False(created.TryGetProperty("path", out _)); // serversökvägen lämnas inte ut

        var status = await c.GetFromJsonAsync<JsonElement>("/api/admin/backups");
        Assert.Contains(status.GetProperty("backups").EnumerateArray(), b => b.GetProperty("name").GetString() == name);
        var warnings = status.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()).ToList();
        Assert.Contains(warnings, w => w!.Contains("'planerare'"));     // demokontot har standardlösenord
        Assert.Contains(warnings, w => w!.Contains("samma volym"));     // BACKUP_DIR ligger i DATA_DIR i testet

        var file = await c.GetAsync($"/api/admin/backups/{name}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/vnd.sqlite3", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/admin/backups/..%2Fresurs.db")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/admin/backups/resurs-20000101-000000-nattlig.db")).StatusCode);

        var changes = await c.GetFromJsonAsync<JsonElement>("/api/changes?entityType=Databas");
        Assert.Contains(changes.EnumerateArray(), x => x.GetProperty("summary").GetString()!.Contains(name));
    }
}
