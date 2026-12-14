using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Önskemål i planeringen (v1.22). Bara planerare och admin: personen själv och samordnaren ser önskemålen i planen.
/// Läsare och Teammedlem får 403.
/// </summary>
public static class WishEndpoints
{
    public static void MapWishEndpoints(this IEndpointRouteBuilder app)
    {
        // ?team= begränsar till ett team. ?assignment= räknar ut vilka önskemål som matchar uppdraget.
        app.MapGet("/api/people/wishes", async (int? team, int? assignment, AppDbContext db, CancellationToken ct) =>
        {
            var dto = await Wishes.LoadAsync(db, team, assignment, ct);
            return dto is null ? Results.NotFound() : Results.Ok(dto);
        }).RequireAuthorization("Planner");
    }
}
