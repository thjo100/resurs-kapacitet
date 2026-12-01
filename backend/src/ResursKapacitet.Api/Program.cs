using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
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

// Image-varianten "rootless" får inte köras som riktig root (se Services/RootlessGuard.cs).
if (RootlessGuard.Check(Environment.GetEnvironmentVariable, RootlessGuard.TryRead) is { } rootError)
{
    Console.Error.WriteLine($"FEL: {rootError}");
    return 2;
}

// Driftkommandon (--backup, --verify, --restore, --list-backups) – startar inte webbappen.
if (Cli.IsCommand(args)) return await Cli.RunAsync(args);

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---- Datakatalog (SQLite-databas, nycklar) och säkerhetskopior ----
var paths = AppPaths.Resolve(config, builder.Environment.ContentRootPath);
var dataDir = paths.DataDir;
Directory.CreateDirectory(dataDir);

// Bara en instans åt gången får använda datakatalogen.
using var dataLock = DataDirLock.TryAcquire(dataDir);
if (dataLock is null)
{
    Console.Error.WriteLine($"FEL: En annan instans av Resurs & Kapacitet använder redan {dataDir}. " +
                            "Stoppa den först (t.ex. en gammal container på samma volym).");
    return 4;
}

var backupOptions = BackupOptions.From(config, dataDir);
builder.Services.AddSingleton(paths);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new BackupService(backupOptions, paths.DatabasePath,
    sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<BackupService>>()));
builder.Services.AddHostedService<NightlyBackupWorker>();

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(paths.ConnectionString));
builder.Services.AddSingleton<SettingsStore>();
builder.Services.AddSingleton<AppInfo>();
builder.Services.AddScoped<PlanningService>();
builder.Services.AddProblemDetails();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")))
    .SetApplicationName("resurs-kapacitet");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "rk_auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(12);
        o.SlidingExpiration = true;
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

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Planner", p => p.RequireRole(nameof(UserRole.Planerare), nameof(UserRole.Admin)))
    .AddPolicy("Admin", p => p.RequireRole(nameof(UserRole.Admin)));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "okänd",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

// ---- Databas: spärr mot nyare schema, backup före migrering, migrera, seed ----
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    try
    {
        await DatabaseMaintenance.MigrateWithBackupAsync(db, app.Services.GetRequiredService<BackupService>(),
            config.GetValue("ALLOW_NEWER_SCHEMA", false), logger);
    }
    catch (NewerSchemaException ex)
    {
        logger.LogCritical("{Message}", ex.Message);
        return 3;
    }
    await Seed.RunAsync(db, config, logger);
}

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

app.MapAuthEndpoints();
app.MapBackupEndpoints();
app.MapMasterDataEndpoints();
app.MapAssignmentEndpoints();
app.MapAllocationEndpoints();
app.MapAdminEndpoints();
app.MapImportExportEndpoints();

app.Map("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

app.Run();
return 0;

public partial class Program;
