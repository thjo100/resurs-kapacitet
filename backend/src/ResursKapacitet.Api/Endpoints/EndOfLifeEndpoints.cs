using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record EolStatusDto(DateTime? LastRun, string? LastRunBy, EolSyncResult? LastResult, int Linked, int Paused, int ToReview);

public record EolProductDto(string Name, string Label);

public record EolProductsDto(List<EolProductDto> Products, List<ReviewSuggestion> Suggested, string? Error);

public record EolReleaseDto(string Name, string? Label, DateOnly? ReleaseDate, bool IsLts, DateOnly? EolFrom, bool IsEol,
    DateOnly? EoasFrom, OptionLifecycle Effective, string Text);

public record EolProductDetailDto(string Name, string Label, List<EolReleaseDto> Releases, string? Error, DateTime? FetchedAt);

/// <summary>Product null tar bort kopplingen. Release null: versionen tolkas ur värdet.</summary>
public record EolLinkRequest(int OptionId, string? Product, string? Release = null);

public record EolLinkResultDto(ApplicationFieldDto Field, string? Message);

/// <summary>
/// Se över värden. Action: rename (Value, ev. Product och Release), merge (IntoOptionId), link (Product, Release),
/// split (Versions: applikation → nytt värde) eller ignore (Ignore).
/// </summary>
public record ReviewApplyRequest(int OptionId, string Action, string? Value = null, int? IntoOptionId = null,
    string? Product = null, string? Release = null, Dictionary<int, string?>? Versions = null, bool? Ignore = null);

public record ReviewApplyResultDto(string Text, List<ReviewItem> Items, string? Message);

/// <summary>endoflife.date i applikationsfälten (v1.24). Allt kräver Admin.</summary>
public static class EndOfLifeEndpoints
{
    public static void MapEndOfLifeEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/applications/endoflife").RequireAuthorization("Admin");

        g.MapGet("/status", async (AppDbContext db) => await StatusAsync(db));

        // Knappen Hämta från endoflife.date.
        g.MapPost("/sync", async (AppDbContext db, EndOfLifeClient client, ClaimsPrincipal user, CancellationToken ct) =>
        {
            await EndOfLifeSync.RunFromButtonAsync(db, client, user.DisplayName(), ct);
            return await StatusAsync(db);
        });

        g.MapGet("/products", async (string? q, string? value, AppDbContext db, EndOfLifeClient client, CancellationToken ct) =>
        {
            var (products, error) = await EndOfLifeSync.ProductsAsync(db, client, ct);
            var query = EndOfLife.Squash(q ?? "");
            var suggested = new List<ReviewSuggestion>();
            if (!string.IsNullOrWhiteSpace(value))
            {
                var p = EndOfLife.Parse(value);
                if (p.Product is not null)
                    suggested.Add(new ReviewSuggestion(p.Product.Display, p.Product.Display, p.Product.Slug,
                        p.Version is null ? null : EndOfLife.DefaultRelease(p.Product.Slug, p.Version)));
                if (p.Second is not null) suggested.Add(new ReviewSuggestion(p.Second.Display, p.Second.Display, p.Second.Slug));
            }
            var hits = query.Length == 0
                ? products.Where(p => suggested.Any(s => s.Product == p.Name)).ToList()
                : products.Select(p => (p, Rank: Rank(p, query))).Where(x => x.Rank < 3).OrderBy(x => x.Rank)
                    .ThenBy(x => x.p.Label, StringComparer.OrdinalIgnoreCase).Select(x => x.p).Take(15).ToList();
            // Förslagen finns med även om produktlistan inte gick att hämta.
            foreach (var s in suggested.Where(s => hits.All(h => h.Name != s.Product)))
                hits.Insert(0, new EolProductRef(s.Product!, s.Text, []));
            return new EolProductsDto(hits.Select(p => new EolProductDto(p.Name, p.Label)).ToList(), suggested, error);
        });

        g.MapGet("/products/{product}", async (string product, AppDbContext db, EndOfLifeClient client, CancellationToken ct) =>
        {
            if (!EndOfLife.IsValidProduct(product)) return Results.Problem("Ogiltigt produktnamn.", statusCode: 400);
            var (p, error, _) = await EndOfLifeSync.FetchAsync(db, client, product, ct, TimeSpan.FromHours(1));
            await db.SaveChangesAsync(ct);
            if (p is null) return Results.Problem(error ?? "endoflife.date svarade inte.", statusCode: error == EndOfLifeSync.NotFound(product) ? 404 : 502);
            var today = Lifecycles.Today;
            var fetchedAt = await db.EndOfLifeCache.Where(c => c.Product == product).Select(c => (DateTime?)c.FetchedAt).FirstOrDefaultAsync(ct);
            return Results.Ok(new EolProductDetailDto(p.Name, p.Label, p.Releases.Select(r =>
            {
                var eff = Lifecycles.Effective(r.IsEol && r.EolFrom is null ? OptionLifecycle.EjSupporterad : OptionLifecycle.Aktuell, r.EolFrom, today);
                return new EolReleaseDto(r.Name, r.Label, r.ReleaseDate, r.IsLts, r.EolFrom, r.IsEol, r.EoasFrom, eff,
                    Lifecycles.Describe(eff, r.EolFrom, today));
            }).ToList(), error, fetchedAt));
        });

        // Koppla ett värde (dialogen Koppla, Koppla igen) eller ta bort kopplingen.
        g.MapPost("/link", async (EolLinkRequest req, AppDbContext db, EndOfLifeClient client, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var option = await db.ApplicationFieldOptions.Include(o => o.Field).FirstOrDefaultAsync(o => o.Id == req.OptionId, ct);
            if (option?.Field is not { } field) return Results.NotFound();
            var label = Lifecycles.Label(field.Name, option.Value);
            string? message = null;
            if (string.IsNullOrWhiteSpace(req.Product))
            {
                option.EolProduct = null;
                option.EolRelease = null;
                option.EolPaused = field.EolProduct is not null; // fältets koppling: värdet sätts för hand
                db.Log(user, "Applikationsfält", field.Id, "Ändrad", $"{label} kopplades bort från endoflife.date");
            }
            else
            {
                var product = req.Product.Trim().ToLowerInvariant();
                if (!EndOfLife.IsValidProduct(product)) return Results.Problem("Ogiltigt produktnamn.", statusCode: 400);
                var release = string.IsNullOrWhiteSpace(req.Release) ? null : req.Release.Trim();
                if (release is { Length: > 40 }) return Results.Problem("Versionen är för lång.", statusCode: 400);
                message = await EndOfLifeSync.LinkAsync(db, client, field, option, product, release, ct);
                var link = EndOfLifeSync.LinkOf(option, field);
                db.Log(user, "Applikationsfält", field.Id, "Ändrad",
                    $"{label} kopplades till endoflife.date ({link?.Product} {link?.Release})" +
                    (option.SupportEndsOn is { } d ? $", support upphör {d:yyyy-MM-dd}" : ""));
            }
            await db.SaveChangesAsync(ct);
            var dto = (await ApplicationEndpoints.FieldDtosAsync(db)).First(f => f.Id == field.Id);
            return Results.Ok(new EolLinkResultDto(dto, message));
        });

        // Kortet Ändrat på endoflife.date: ta över och behåll datumet före ändringen.
        g.MapPost("/keep/{optionId:int}", async (int optionId, AppDbContext db, ClaimsPrincipal user) =>
        {
            var option = await db.ApplicationFieldOptions.Include(o => o.Field).FirstOrDefaultAsync(o => o.Id == optionId);
            if (option?.Field is not { } field) return Results.NotFound();
            var from = option.SupportEndsOn;
            option.SupportEndsOn = option.EolPreviousEndsOn;
            option.EolPaused = true;
            option.EolChangedAt = null;
            db.Log(user, "Applikationsfält", field.Id, "Ändrad",
                $"{Lifecycles.Label(field.Name, option.Value)}: tog över datumet från endoflife.date och behöll " +
                $"{EndOfLifeSync.D(option.SupportEndsOn)} (i stället för {EndOfLifeSync.D(from)})");
            await db.SaveChangesAsync();
            return Results.Ok((await ApplicationEndpoints.FieldDtosAsync(db)).First(f => f.Id == field.Id));
        });

        // Dölj ett värde från kortet Ändrat på endoflife.date.
        g.MapPost("/seen/{optionId:int}", async (int optionId, AppDbContext db) =>
        {
            var option = await db.ApplicationFieldOptions.FindAsync(optionId);
            if (option is null) return Results.NotFound();
            option.EolChangedAt = null;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var review = app.MapGroup("/api/applications/fields/review").RequireAuthorization("Admin");
        review.MapGet("/", async (AppDbContext db, CancellationToken ct) => await OptionReview.ComputeAsync(db, ct));
        review.MapPost("/apply", async (ReviewApplyRequest req, AppDbContext db, EndOfLifeClient client, ClaimsPrincipal user,
            CancellationToken ct) => await ApplyAsync(req, db, client, user, ct));
    }

    private static int Rank(EolProductRef p, string query)
    {
        var name = EndOfLife.Squash(p.Name);
        var label = EndOfLife.Squash(p.Label);
        if (name == query || label == query || p.Aliases.Any(a => EndOfLife.Squash(a) == query)) return 0;
        if (name.StartsWith(query) || label.StartsWith(query)) return 1;
        if (name.Contains(query) || label.Contains(query) || p.Aliases.Any(a => EndOfLife.Squash(a).Contains(query))) return 2;
        return 3;
    }

    public static async Task<EolStatusDto> StatusAsync(AppDbContext db)
    {
        var s = await db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new AppSettings();
        var fields = await db.ApplicationFields.AsNoTracking().Include(f => f.Options)
            .Where(f => f.Type == ApplicationFieldType.Lista).ToListAsync();
        var linked = fields.SelectMany(f => f.Options.Where(o => EndOfLifeSync.LinkOf(o, f) is not null)).ToList();
        var review = await OptionReview.ComputeAsync(db);
        return new EolStatusDto(s.EndOfLifeLastRun, s.EndOfLifeLastRunBy, EndOfLifeSync.LastResult(s),
            linked.Count(o => !o.EolPaused), linked.Count(o => o.EolPaused), review.Count(r => OptionReview.IsIssue(r.Kind)));
    }

    private static async Task<IResult> ApplyAsync(ReviewApplyRequest req, AppDbContext db, EndOfLifeClient client,
        ClaimsPrincipal user, CancellationToken ct)
    {
        static IResult Bad(string msg, int status = 400) => Results.Problem(msg, statusCode: status);
        var option = await db.ApplicationFieldOptions.Include(o => o.Field).ThenInclude(f => f!.Options)
            .FirstOrDefaultAsync(o => o.Id == req.OptionId, ct);
        if (option?.Field is not { } field) return Results.NotFound();
        var values = await db.ApplicationFieldValues.Include(v => v.Application).Where(v => v.FieldId == field.Id).ToListAsync(ct);
        var old = option.Value;
        string text;
        string? message = null;

        switch (req.Action)
        {
            case "rename":
            {
                var value = ApplicationViews.Clean(req.Value);
                if (value is null) return Bad("Ange ett nytt namn.");
                if (value.Length > ApplicationViews.OptionMaxLength) return Bad($"Namnet får vara högst {ApplicationViews.OptionMaxLength} tecken.");
                var existing = field.Options.FirstOrDefault(o => o.Id != option.Id && string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                {
                    text = Merge(db, field, option, existing, values);
                    break;
                }
                foreach (var v in values.Where(v => ApplicationViews.HasValue(v.Value, old))) v.Value = ApplicationViews.ReplaceValue(v.Value, old, value);
                option.Value = value;
                text = $"{old} heter nu {value}";
                if (req.Product is { } p && EndOfLife.IsValidProduct(p))
                {
                    message = await EndOfLifeSync.LinkAsync(db, client, field, option, p, req.Release, ct);
                    text += $" och följer {p} {req.Release} på endoflife.date".Replace("  ", " ");
                }
                break;
            }
            case "merge":
            {
                var into = field.Options.FirstOrDefault(o => o.Id == req.IntoOptionId && o.Id != option.Id);
                if (into is null) return Bad("Välj ett värde i samma fält att slå ihop med.");
                text = Merge(db, field, option, into, values);
                break;
            }
            case "link":
            {
                if (req.Product is not { } p || !EndOfLife.IsValidProduct(p)) return Bad("Välj en produkt.");
                message = await EndOfLifeSync.LinkAsync(db, client, field, option, p, req.Release, ct);
                text = $"{old} kopplades till {p} {req.Release} på endoflife.date".Replace("  ", " ");
                break;
            }
            case "ignore":
            {
                option.EolIgnore = req.Ignore ?? true;
                text = option.EolIgnore ? $"{old} markerades som satt för hand med flit" : $"{old} räknas som otolkat igen";
                break;
            }
            case "split":
            {
                var chosen = (req.Versions ?? []).Select(kv => (AppId: kv.Key, Value: ApplicationViews.Clean(kv.Value)))
                    .Where(x => x.Value is not null).ToList();
                if (chosen.Count == 0) return Bad("Välj version för minst en applikation.");
                var parts = new List<string>();
                foreach (var (appId, raw) in chosen)
                {
                    var value = raw!;
                    if (value.Length > ApplicationViews.OptionMaxLength) return Bad($"{value[..20]}… är för långt.");
                    var fv = values.FirstOrDefault(v => v.ApplicationId == appId && ApplicationViews.HasValue(v.Value, old));
                    if (fv is null) continue;
                    var target = field.Options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
                    if (target is null)
                    {
                        target = new ApplicationFieldOption { Value = value, SortOrder = field.Options.Count + 1 };
                        field.Options.Add(target);
                        var parsed = EndOfLife.Parse(value, field.EolProduct);
                        if (field.EolProduct is null && parsed is { Product: { } prod, Version: { } ver })
                            message = await EndOfLifeSync.LinkAsync(db, client, field, target, prod.Slug,
                                EndOfLife.DefaultRelease(prod.Slug, ver), ct) ?? message;
                    }
                    fv.Value = ApplicationViews.ReplaceValue(fv.Value, old, target.Value);
                    parts.Add($"{fv.Application?.Name}: {target.Value}");
                }
                text = $"{old} fick version per applikation ({string.Join(", ", parts)})";
                if (values.All(v => !ApplicationViews.HasValue(v.Value, old)))
                {
                    field.Options.Remove(option);
                    db.ApplicationFieldOptions.Remove(option);
                    text += $", och {old} togs bort ur listan";
                }
                break;
            }
            default:
                return Bad("Okänd åtgärd.");
        }

        db.Log(user, "Applikationsfält", field.Id, "Ändrad", $"Se över värden i {field.Name}: {text}");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new ReviewApplyResultDto(text, await OptionReview.ComputeAsync(db, ct), message));
    }

    /// <summary>Slår ihop ett värde med ett annat: applikationerna byter värde och värdet tas bort ur listan.</summary>
    private static string Merge(AppDbContext db, ApplicationField field, ApplicationFieldOption from, ApplicationFieldOption into,
        List<ApplicationFieldValue> values)
    {
        var moved = values.Where(v => ApplicationViews.HasValue(v.Value, from.Value)).ToList();
        foreach (var v in moved) v.Value = ApplicationViews.ReplaceValue(v.Value, from.Value, into.Value);
        // Uppgraderingsuppdrag som pekar på värdet följer med.
        foreach (var a in db.Assignments.Where(a => a.UpgradeOptionId == from.Id)) a.UpgradeOptionId = into.Id;
        field.Options.Remove(from);
        db.ApplicationFieldOptions.Remove(from);
        return $"{from.Value} slogs ihop med {into.Value}" + (moved.Count > 0
            ? $" ({string.Join(", ", moved.Select(v => v.Application?.Name).OfType<string>().Order(ApplicationViews.Swedish))})" : "");
    }
}
