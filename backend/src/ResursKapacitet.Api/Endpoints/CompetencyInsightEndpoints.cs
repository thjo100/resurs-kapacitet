using System.Security.Claims;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;
using ResursKapacitet.Api.Services.Xlsx;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Utbildningssamordnarens översikt och matris (v1.21). Översikten, matrisen och Excel-exporten kräver Utbildning
/// (Utbildningssamordnare eller Admin). Linsen Nivåer får också planerare, men bara siffror och först vid 3 svar.
/// </summary>
public static class CompetencyInsightEndpoints
{
    public static void MapCompetencyInsightEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/competency");

        g.MapGet("/overview", async (int? period, int? team, AppDbContext db, SettingsStore store, CancellationToken ct) =>
        {
            var d = await CompetencyInsights.LoadAsync(db, await store.GetAsync(ct), period, team, ct);
            return d is null ? Results.NotFound() : Results.Ok(CompetencyInsights.Overview(d));
        }).RequireAuthorization("Utbildning");

        g.MapGet("/levels", async (int? period, int? team, AppDbContext db, SettingsStore store, ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var coordinator = CompetencyPlans.IsCoordinator(user);
            if (!coordinator && !CompetencyPlans.IsPlanner(user)) return Results.Forbid();
            var d = await CompetencyInsights.LoadAsync(db, await store.GetAsync(ct), period, team, ct);
            return d is null ? Results.NotFound() : Results.Ok(CompetencyInsights.Levels(d, names: coordinator));
        }).RequireAuthorization();

        g.MapGet("/matrix", async (int? period, int? team, AppDbContext db, SettingsStore store, CancellationToken ct) =>
        {
            var d = await CompetencyInsights.LoadAsync(db, await store.GetAsync(ct), period, team, ct);
            return d is null ? Results.NotFound() : Results.Ok(CompetencyInsights.Matrix(d));
        }).RequireAuthorization("Utbildning");

        g.MapGet("/matrix.xlsx", async (int? period, int? team, AppDbContext db, SettingsStore store, CancellationToken ct) =>
        {
            var d = await CompetencyInsights.LoadAsync(db, await store.GetAsync(ct), period, team, ct);
            if (d is null) return Results.NotFound();
            var teamName = team is { } tid ? (await db.Teams.FindAsync([tid], ct))?.Name : null;
            return Results.File(CompetencyMatrixXlsx.Build(d, teamName), CompetencyPlanXlsx.ContentType,
                CompetencyMatrixXlsx.FileName(d, teamName));
        }).RequireAuthorization("Utbildning");
    }
}
