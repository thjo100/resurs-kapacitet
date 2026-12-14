using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>En ändring vid en hämtning: värdet, datumet före och efter och livscykeln som gäller nu.</summary>
public record EolChange(int OptionId, string Label, DateOnly? From, DateOnly? To, OptionLifecycle Effective, string Text,
    bool LifecycleChanged);

/// <summary>Ett värde som inte gick att hämta, med skälet.</summary>
public record EolError(int? OptionId, string Label, string Reason);

/// <summary>Sammanfattningen efter en hämtning (v1.24). Sparas i inställningarna och visas vid knappen.</summary>
public record EolSyncResult(DateTime At, string By, double Seconds, int Checked, int Products, int NewDates,
    int LifecycleChanged, int Failed, int Unchanged, int Paused, List<EolChange> Changes, List<EolError> Errors)
{
    /// <summary>Kortversionen vid knappen: "2 nya datum, 1 gick inte att hämta".</summary>
    public string Short()
    {
        var parts = new List<string>();
        if (NewDates > 0) parts.Add(NewDates == 1 ? "1 nytt datum" : $"{NewDates} nya datum");
        if (LifecycleChanged > 0) parts.Add(LifecycleChanged == 1 ? "1 ändrad livscykel" : $"{LifecycleChanged} ändrade livscykel");
        if (Failed > 0) parts.Add($"{Failed} gick inte att hämta");
        return parts.Count == 0 ? "inga ändringar" : string.Join(", ", parts);
    }
}

/// <summary>Hämtning och koppling mot endoflife.date (v1.24). Körs bara när admin trycker Hämta eller kopplar ett värde.</summary>
public static class EndOfLifeSync
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Produkt och version på endoflife.date som värdet följer, eller null om det inte är kopplat.</summary>
    public static (string Product, string Release)? LinkOf(ApplicationFieldOption o, ApplicationField f)
    {
        if (o.EolProduct is { } p) return (p, o.EolRelease ?? EndOfLife.Parse(o.Value, p).Version ?? o.Value);
        if (f.EolProduct is { } fp && EndOfLife.Parse(o.Value, fp) is { Version: { } v, Extra: "" })
            return (fp, EndOfLife.DefaultRelease(fp, v));
        return null;
    }

    public static string? RefOf(ApplicationFieldOption o, ApplicationField f) => LinkOf(o, f) is { } l ? $"{l.Product} {l.Release}" : null;

    /// <summary>Hämtar en produkt. Svarar inte tjänsten används det senast sparade svaret, om det finns.</summary>
    public static async Task<(EolProduct? Product, string? Error, bool FromCache)> FetchAsync(AppDbContext db, EndOfLifeClient client,
        string product, CancellationToken ct = default, TimeSpan? maxAge = null)
    {
        var cached = await db.EndOfLifeCache.FirstOrDefaultAsync(c => c.Product == product, ct);
        if (cached is not null && maxAge is { } age && DateTime.UtcNow - cached.FetchedAt < age)
            return (EndOfLife.ParseProduct(product, cached.Json), null, true);
        try
        {
            var json = await client.GetProductJsonAsync(product, ct);
            var parsed = EndOfLife.ParseProduct(product, json);
            if (cached is null) db.EndOfLifeCache.Add(new EndOfLifeCacheEntry { Product = product, Json = json, FetchedAt = DateTime.UtcNow });
            else { cached.Json = json; cached.FetchedAt = DateTime.UtcNow; }
            return (parsed, null, false);
        }
        catch (EndOfLifeNotFoundException)
        {
            return (null, NotFound(product), false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or ArgumentException)
        {
            var reason = e is TaskCanceledException ? "Svaret kom inte fram i tid." : e is JsonException ? "Svaret gick inte att läsa." : "endoflife.date svarade inte.";
            if (cached is not null) return (EndOfLife.ParseProduct(product, cached.Json), reason, true);
            return (null, reason, false);
        }
    }

    /// <summary>Produktlistan, högst en vecka gammal. Svarar inte tjänsten används den sparade.</summary>
    public static async Task<(List<EolProductRef> Products, string? Error)> ProductsAsync(AppDbContext db, EndOfLifeClient client,
        CancellationToken ct = default)
    {
        var cached = await db.EndOfLifeCache.FirstOrDefaultAsync(c => c.Product == EndOfLife.ProductsCacheKey, ct);
        if (cached is not null && DateTime.UtcNow - cached.FetchedAt < TimeSpan.FromDays(7))
            return (EndOfLife.ParseProducts(cached.Json), null);
        try
        {
            var json = await client.GetProductsJsonAsync(ct);
            var list = EndOfLife.ParseProducts(json);
            if (cached is null) db.EndOfLifeCache.Add(new EndOfLifeCacheEntry { Product = EndOfLife.ProductsCacheKey, Json = json, FetchedAt = DateTime.UtcNow });
            else { cached.Json = json; cached.FetchedAt = DateTime.UtcNow; }
            await db.SaveChangesAsync(ct);
            return (list, null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or EndOfLifeNotFoundException)
        {
            return (cached is null ? [] : EndOfLife.ParseProducts(cached.Json), "endoflife.date svarade inte.");
        }
    }

    /// <summary>
    /// Hämtar datumen för de kopplade värdena (alla, eller de som only väljer). Ett nytt datum gäller direkt, och
    /// datumet före sparas så att admin kan behålla det. Värden som admin tagit över hämtas inte.
    /// </summary>
    public static async Task<EolSyncResult> RunAsync(AppDbContext db, EndOfLifeClient client, string user,
        Func<ApplicationFieldOption, bool>? only = null, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        var today = Lifecycles.Today;
        var fields = await db.ApplicationFields.Include(f => f.Options)
            .Where(f => f.Type == ApplicationFieldType.Lista).ToListAsync(ct);
        var linked = fields.SelectMany(f => f.Options.Select(o => (Field: f, Option: o, Link: LinkOf(o, f))))
            .Where(x => x.Link is not null && (only is null || only(x.Option))).ToList();
        var paused = linked.Count(x => x.Option.EolPaused);
        var todo = linked.Where(x => !x.Option.EolPaused).ToList();
        var products = todo.Select(x => x.Link!.Value.Product).Distinct().ToList();

        var fetched = new Dictionary<string, (EolProduct? Product, string? Error, bool FromCache)>();
        foreach (var p in products) fetched[p] = await FetchAsync(db, client, p, ct);

        var changes = new List<EolChange>();
        var errors = new List<EolError>();
        var unchanged = 0;
        foreach (var (field, option, link) in todo)
        {
            var label = Lifecycles.Label(field.Name, option.Value);
            var (product, error, fromCache) = fetched[link!.Value.Product];
            if (product is null || fromCache)
            {
                errors.Add(new EolError(option.Id, label, (error ?? "endoflife.date svarade inte.") +
                    (option.EolSyncedAt is not null ? " Datumet från förra hämtningen gäller." : "")));
                continue;
            }
            var release = EndOfLife.MatchRelease(product.Releases, link.Value.Release);
            if (release is null)
            {
                errors.Add(new EolError(option.Id, label, $"Versionen {link.Value.Release} finns inte för {product.Name} på endoflife.date."));
                continue;
            }
            option.EolSyncedAt = DateTime.UtcNow;
            var before = Lifecycles.Effective(option, today);
            var newEnd = release.EolFrom;
            var lifecycle = option.Lifecycle;
            // Slut på support utan datum: ej supporterad.
            if (release.IsEol && newEnd is null) lifecycle = OptionLifecycle.EjSupporterad;
            if (newEnd == option.SupportEndsOn && lifecycle == option.Lifecycle) { unchanged++; continue; }
            var from = option.SupportEndsOn;
            if (newEnd != option.SupportEndsOn)
            {
                option.EolPreviousEndsOn = option.SupportEndsOn;
                option.SupportEndsOn = newEnd;
                option.EolChangedAt = DateTime.UtcNow;
            }
            option.Lifecycle = lifecycle;
            var after = Lifecycles.Effective(option, today);
            changes.Add(new EolChange(option.Id, label, from, newEnd, after, Lifecycles.Describe(after, newEnd, today), before != after));
        }

        var result = new EolSyncResult(started, user, Math.Round((DateTime.UtcNow - started).TotalSeconds, 1), todo.Count,
            products.Count, changes.Count(c => c.From != c.To), changes.Count(c => c.LifecycleChanged), errors.Count,
            unchanged, paused, changes, errors);
        return result;
    }

    /// <summary>Kör hämtningen från knappen: sparar sammanfattningen och skriver ändringsloggen.</summary>
    public static async Task<EolSyncResult> RunFromButtonAsync(AppDbContext db, EndOfLifeClient client, string user, CancellationToken ct = default)
    {
        var result = await RunAsync(db, client, user, null, ct);
        var settings = await db.Settings.FirstOrDefaultAsync(ct);
        if (settings is null) db.Settings.Add(settings = new AppSettings());
        settings.EndOfLifeLastRun = result.At;
        settings.EndOfLifeLastRunBy = user;
        var json = JsonSerializer.Serialize(result, Json);
        settings.EndOfLifeLastResult = json.Length > 20000 ? JsonSerializer.Serialize(result with { Changes = result.Changes.Take(50).ToList(),
            Errors = result.Errors.Take(50).ToList() }, Json) : json;
        var details = result.Changes.Select(c => $"{c.Label}: {D(c.From)} → {D(c.To)}")
            .Concat(result.Errors.Select(e => $"{e.Label}: {e.Reason}")).ToList();
        db.Log(user, "Applikationsfält", null, "Hämtat",
            $"Livscykeln hämtades från endoflife.date: {result.Checked} värden kontrollerade, {result.Short()}" +
            (details.Count > 0 ? ". " + string.Join(", ", details) : ""));
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>Felet när produkten inte finns på endoflife.date.</summary>
    public static string NotFound(string product) => $"Produkten {product} finns inte på endoflife.date.";

    public static string D(DateOnly? d) => d?.ToString("yyyy-MM-dd") ?? "–";

    public static EolSyncResult? LastResult(AppSettings s)
    {
        if (string.IsNullOrEmpty(s.EndOfLifeLastResult)) return null;
        try { return JsonSerializer.Deserialize<EolSyncResult>(s.EndOfLifeLastResult, Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Kopplar ett värde till en produkt och version och hämtar datumet direkt. Går hämtningen inte sparas kopplingen
    /// ändå, och datumet kommer vid nästa hämtning. Returnerar ett meddelande om något inte gick.
    /// </summary>
    public static async Task<string?> LinkAsync(AppDbContext db, EndOfLifeClient client, ApplicationField field,
        ApplicationFieldOption option, string product, string? release, CancellationToken ct = default)
    {
        option.EolProduct = field.EolProduct == product && release is null ? null : product;
        option.EolRelease = release;
        option.EolPaused = false;
        option.EolIgnore = false;
        var link = LinkOf(option, field);
        if (link is null) return "Värdet har ingen version att koppla.";
        var (p, error, fromCache) = await FetchAsync(db, client, link.Value.Product, ct, TimeSpan.FromHours(1));
        if (p is null) return error;
        var r = EndOfLife.MatchRelease(p.Releases, link.Value.Release);
        if (r is null) return $"Versionen {link.Value.Release} finns inte för {p.Name} på endoflife.date.";
        if (option.SupportEndsOn != r.EolFrom) option.SupportEndsOn = r.EolFrom;
        if (r.IsEol && r.EolFrom is null) option.Lifecycle = OptionLifecycle.EjSupporterad;
        option.EolSyncedAt = fromCache && error is not null ? option.EolSyncedAt : DateTime.UtcNow;
        option.EolChangedAt = null;
        option.EolPreviousEndsOn = null;
        return error is null ? null : error + " Datumet kommer från förra hämtningen.";
    }
}
