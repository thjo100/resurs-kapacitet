using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;
using ResursKapacitet.Api.Services;

// Används av containerns HEALTHCHECK (den officiella .NET-imagen saknar curl/wget).
if (args.Contains("--healthcheck"))
{
    var port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")?.Split(';')[0] ?? "8080";
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var res = await http.GetAsync($"http://127.0.0.1:{port}/api/health");
        return res.IsSuccessStatusCode ? 0 : 1;
    }
    catch
    {
        return 1;
    }
}

// Används av tjänsten backup i compose.yaml: en hel kopia av databasen och nycklarna, även medan appen kör.
if (args.Contains("--backup"))
    return await DatabaseBackup.RunCommandAsync(args);

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
// Hemligheter som filer (v1.26): varje fil i /run/secrets blir en inställning, t.ex. filen Oidc__ClientSecret blir
// Oidc:ClientSecret. Så hamnar hemligheten varken i compose.yaml, i miljövariablerna eller i säkerhetskopian.
config.AddKeyPerFile(config["SECRETS_DIR"] is { Length: > 0 } secretsDir ? secretsDir : "/run/secrets", optional: true);
var sso = SsoOptions.From(config);
// Krypteringsnyckeln för medarbetarsamtalen (v1.28), som fil i /run/secrets/samtal-nyckel. Se Services/ConversationCrypto.cs.
if (ConversationCrypto.Configure(config) is { } keyError)
{
    Console.Error.WriteLine($"FEL: {keyError}");
    return 6;
}

// ---- Datakatalog (SQLite-databas, nycklar, backuper) ----
var dataDir = config["DATA_DIR"];
if (string.IsNullOrWhiteSpace(dataDir)) dataDir = Path.Combine(builder.Environment.ContentRootPath, "data");
Directory.CreateDirectory(dataDir);
var connectionString = config.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
    connectionString = $"Data Source={Path.Combine(dataDir, "resurs.db")}";

// Appen måste få skriva i databasen. Fel ägare på filen ger annars ett svårbegripligt fel lite senare.
if (DatabaseMaintenance.CheckWritable(dataDir, new SqliteConnectionStringBuilder(connectionString).DataSource) is { } writeError)
{
    Console.Error.WriteLine($"FEL: {writeError}");
    return 5;
}

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString));
builder.Services.AddSingleton<SettingsStore>();
builder.Services.AddSingleton<AppInfo>();
builder.Services.AddScoped<PlanningService>();
// Säkerhetslarm (v1.28): skrivs i en egen anslutning och kontrolleras vid start och varje timme.
builder.Services.AddSingleton<SecurityAlerts>();
builder.Services.AddHostedService<SecurityAlertMonitor>();
// Checklistor (v1.39): kontrollerna och avstängningen av konton körs varje timme.
builder.Services.AddHostedService<ChecklistMonitor>();
// Borta i dag (v1.41): gallring efter 30 dagar och påminnelse till chefen, varje timme.
builder.Services.AddHostedService<DayAbsenceMonitor>();
// endoflife.date (v1.24): bara när admin trycker Hämta eller kopplar ett värde.
builder.Services.AddHttpClient<EndOfLifeClient>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(15);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("resurs-kapacitet");
});
builder.Services.AddProblemDetails();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")))
    .SetApplicationName("resurs-kapacitet");

builder.Services.AddSingleton(sso);
var auth = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme);
auth.AddCookie(o =>
    {
        o.Cookie.Name = "rk_auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(12);
        o.SlidingExpiration = true;
        // Kontot läses vid varje anrop: en ändrad roll gäller från nästa anrop (se Services/Roles.cs).
        o.Events.OnValidatePrincipal = Roles.RefreshPrincipal;
        o.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
// Inloggning med SSO via OpenID Connect (v1.26), bara när Oidc__Authority, Oidc__ClientId och hemligheten är satta.
if (sso.Enabled) auth.AddSsoLogin(sso, builder.Environment.IsDevelopment());

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Planner", p => p.RequireRole(nameof(UserRole.Planerare), nameof(UserRole.Admin)))
    .AddPolicy("Admin", p => p.RequireRole(nameof(UserRole.Admin)))
    // Tilläggsrollen Utbildningssamordnare (v1.18). Admin har samma åtkomst.
    // Utbildning: andras kompetensplaner och planperioderna. Kompetensmodell: kompetensmatrisen och kurserna.
    .AddPolicy("Utbildning", p => p.RequireRole(Roles.Utbildningssamordnare, nameof(UserRole.Admin)))
    .AddPolicy("Kompetensmodell", p => p.RequireRole(Roles.Utbildningssamordnare, nameof(UserRole.Admin)))
    // Funktionschef (v1.28): Mina medarbetare och samtalsperioder. Samtalen själva styrs inte av någon roll.
    .AddPolicy("Funktionschef", p => p.RequireRole(Roles.Funktionschef));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "okänd",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // Förslag kan lämnas utan inloggning: högst 20 per kvart från samma adress.
    o.AddPolicy("feedback", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "okänd",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(15) }));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

// ---- Databas: backup före migrering, migrera, seed ----
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    await DatabaseMaintenance.MigrateWithBackupAsync(db, dataDir, logger);
    await Seed.RunAsync(db, config, logger);
    // Kompetenskatalogen (v1.16) byggs från texten där kopplingarna saknas eller skiljer sig.
    await SkillCatalog.SyncAsync(db, logger);
    // Startmallen för medarbetarsamtal (v1.28).
    await Conversations.EnsureTemplateAsync(db);
    // Standardmallarna för checklistor (v1.39).
    await Onboarding.EnsureTemplatesAsync(db);
}
if (!ConversationCrypto.Available)
    app.Logger.LogInformation("Medarbetarsamtal är avstängda: krypteringsnyckeln saknas (/run/secrets/samtal-nyckel, se README).");

if (sso.Enabled)
    app.Logger.LogInformation("Inloggning med SSO är på ({Authority}, klient {ClientId})", sso.Authority, sso.ClientId);
else if (!string.IsNullOrWhiteSpace(sso.Authority))
    app.Logger.LogWarning("Oidc__Authority är satt men {Missing} saknas. Inloggning med SSO är avstängd.",
        string.IsNullOrWhiteSpace(sso.ClientId) ? "Oidc__ClientId" : "hemligheten (Oidc__ClientSecret)");

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Filer med hash i namnet (Vite /assets) cachas länge, index.html aldrig – då syns nya versioner direkt.
        ctx.Context.Response.Headers.CacheControl = ctx.Context.Request.Path.StartsWithSegments("/assets")
            ? "public, max-age=31536000, immutable"
            : "no-cache";
    },
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Om admin har valt "Kräv inloggning för att se planeringen" spärras läs-API:erna för anonyma.
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path;
    if (path.StartsWithSegments("/api") &&
        !path.StartsWithSegments("/api/auth") &&
        !path.StartsWithSegments("/api/health") &&
        !path.StartsWithSegments("/api/version") &&
        !path.StartsWithSegments("/api/releases") &&
        ctx.User.Identity?.IsAuthenticated != true)
    {
        var settings = await ctx.RequestServices.GetRequiredService<SettingsStore>().GetAsync(ctx.RequestAborted);
        if (settings.RequireLoginToView)
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
    }
    await next();
});

app.MapGet("/api/health", async (AppDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503));
app.MapGet("/api/version", (AppInfo info) => info.Version);
app.MapGet("/api/releases", (AppInfo info) => info.ReleaseNotes);

app.MapGet("/api/admin/backup", async (AppDbContext db) =>
{
    var file = Path.Combine(Path.GetTempPath(), $"resurs-backup-{Guid.NewGuid():N}.db");
    byte[] bytes;
    try
    {
        await db.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", file);
        await DatabaseBackup.CheckAsync(file);
        bytes = await File.ReadAllBytesAsync(file);
    }
    finally
    {
        File.Delete(file);
    }
    return Results.File(bytes, "application/vnd.sqlite3", $"resurs-kapacitet-{DateTime.Now:yyyy-MM-dd-HHmm}.db");
}).RequireAuthorization("Admin");

app.MapAuthEndpoints();
app.MapMasterDataEndpoints();
app.MapAssignmentEndpoints();
app.MapAllocationEndpoints();
app.MapAdminEndpoints();
app.MapImportExportEndpoints();
app.MapPageEndpoints();
app.MapApplicationEndpoints();
app.MapLifecycleEndpoints();
app.MapEndOfLifeEndpoints();
app.MapFeedbackEndpoints();
app.MapContactEndpoints();
app.MapSkillEndpoints();
app.MapFocusAreaEndpoints();
app.MapCompetencyEndpoints();
app.MapCompetencyPlanEndpoints();
app.MapCompetencyInsightEndpoints();
app.MapWishEndpoints();
app.MapConversationEndpoints();
app.MapSecurityAlertEndpoints();
app.MapAbsenceEndpoints();
app.MapDayAbsenceEndpoints();
app.MapCalendarEndpoints();
app.MapWorkdayEndpoints();
app.MapManagerNoteEndpoints();
app.MapChecklistEndpoints();
app.MapLeadershipEndpoints();

app.Map("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

app.Run();
return 0;

public partial class Program;

internal static class DatabaseMaintenance
{
    /// <summary>
    /// Kontrollerar att appen får skriva i datakatalogen och databasfilen. Returnerar ett felmeddelande, annars null.
    /// Vanlig orsak: filen har kopierats in som root eller skapats av en container som körts som en annan användare.
    /// </summary>
    public static string? CheckWritable(string dataDir, string databasePath)
    {
        try
        {
            var probe = Path.Combine(dataDir, $".skrivtest-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            if (File.Exists(databasePath))
            {
                using var _ = File.Open(databasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            }
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return $"Appen (användare '{Environment.UserName}') får inte skriva i {databasePath}. Ingen data har ändrats. " +
                   "Filen ägs troligen av fel användare. Rätta det med (i katalogen med compose.yaml): " +
                   "docker-compose run --rm backup \"chown -R 1654:1654 /data\" – se README, Felsökning.";
        }
    }

    public static async Task MigrateWithBackupAsync(AppDbContext db, string dataDir, ILogger logger)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count == 0) return;

        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        if (applied.Count > 0 && db.Database.GetDbConnection() is SqliteConnection conn &&
            File.Exists(conn.DataSource))
        {
            var backupDir = Path.Combine(dataDir, "backups");
            Directory.CreateDirectory(backupDir);
            var target = Path.Combine(backupDir, $"resurs-{DateTime.UtcNow:yyyyMMdd-HHmmss}-fore-{pending[^1]}.db");
            // VACUUM INTO ger en konsistent kopia även när databasen kör i WAL-läge.
            await db.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", target);
            logger.LogInformation("Säkerhetskopia före uppgradering: {Backup}", target);

            // Behåll de 10 senaste backuperna.
            foreach (var old in new DirectoryInfo(backupDir).GetFiles("resurs-*.db")
                         .OrderByDescending(f => f.CreationTimeUtc).Skip(10))
                old.Delete();
        }

        logger.LogInformation("Kör databasmigreringar: {Migrations}", string.Join(", ", pending));
        await db.Database.MigrateAsync();
    }
}
