using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Ett förslag för ett värde: nytt namn, värdet att slå ihop med eller produkten att koppla till.</summary>
public record ReviewSuggestion(string Value, string Text, string? Product = null, string? Release = null, int? IntoOptionId = null);

/// <summary>
/// Ett värde att se över (v1.24). Kind: dubblett, namnet, version, tva (två tekniker), okand eller koppla (kan
/// kopplas som det är). Versions: versioner att välja per applikation när versionen saknas.
/// </summary>
public record ReviewItem(int OptionId, int FieldId, string FieldName, string Value, string Kind, string Why,
    List<ReviewAppDto> Apps, List<ReviewSuggestion> Suggestions, List<string> Versions);

public record ReviewAppDto(int Id, string Name);

/// <summary>
/// Se över värden i applikationsfälten (v1.24): namn som inte går att tolka, dubbletter, version som saknas,
/// två tekniker i ett värde och okända produkter. Förslagen räknas fram vid varje visning, inget sparas utom
/// markeringen Satt för hand med flit.
/// </summary>
public static class OptionReview
{
    public static readonly Dictionary<string, string> KindNames = new()
    {
        ["dubblett"] = "dubblett", ["namnet"] = "namnet", ["version"] = "version saknas", ["tva"] = "två tekniker",
        ["okand"] = "okänd", ["koppla"] = "kan kopplas",
    };

    /// <summary>Kinds som räknas som otolkade (koppla är tolkat, bara inte kopplat).</summary>
    public static bool IsIssue(string kind) => kind != "koppla";

    public record AppValue(int FieldId, string Value, int AppId, string AppName);

    public static async Task<List<ReviewItem>> ComputeAsync(AppDbContext db, CancellationToken ct = default)
    {
        var fields = await db.ApplicationFields.AsNoTracking().Include(f => f.Options)
            .Where(f => f.Type == ApplicationFieldType.Lista).OrderBy(f => f.SortOrder).ToListAsync(ct);
        var values = await db.ApplicationFieldValues.AsNoTracking()
            .Select(v => new AppValue(v.FieldId, v.Value, v.ApplicationId, v.Application!.Name)).ToListAsync(ct);
        var cache = await db.EndOfLifeCache.AsNoTracking().Where(c => c.Product != EndOfLife.ProductsCacheKey).ToListAsync(ct);
        var releases = cache.ToDictionary(c => c.Product, c => EndOfLife.ParseProduct(c.Product, c.Json).Releases);
        return Compute(fields, values, releases);
    }

    public static List<ReviewItem> Compute(List<ApplicationField> fields, List<AppValue> values,
        Dictionary<string, List<EolRelease>> releases)
    {
        var items = new List<ReviewItem>();
        foreach (var f in fields.Where(f => f.Type == ApplicationFieldType.Lista))
        {
            var fp = f.EolProduct;
            var options = f.Options.OrderBy(o => o.SortOrder).ThenBy(o => o.Value).ToList();
            var parsed = options.ToDictionary(o => o.Id, o => EndOfLife.Parse(o.Value, fp));
            // Bara fält med teknik: har fältet en produkt, ett kopplat värde eller ett värde som känns igen.
            if (fp is null && options.All(o => o.EolProduct is null && parsed[o.Id].Product is null)) continue;

            List<ReviewAppDto> AppsOf(ApplicationFieldOption o) => values
                .Where(v => v.FieldId == f.Id && string.Equals(v.Value, o.Value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(v => v.AppName, ApplicationViews.Swedish).Select(v => new ReviewAppDto(v.AppId, v.AppName)).ToList();
            string? CanonicalOf(ApplicationFieldOption o) => EndOfLife.Canonical(parsed[o.Id], fp is not null);
            string KeyOf(ApplicationFieldOption o) =>
                parsed[o.Id] is { Product: not null, Extra: "" or ".x", Second: null } && CanonicalOf(o) is { } c
                    ? EndOfLife.Squash(c) : EndOfLife.Squash(o.Value);

            var chosen = options.GroupBy(KeyOf).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g
                .OrderByDescending(o => o.Value == CanonicalOf(o))
                .ThenByDescending(o => AppsOf(o).Count)
                .ThenBy(o => o.SortOrder).First());

            foreach (var o in options)
            {
                if (o.EolIgnore) continue;
                var p = parsed[o.Id];
                var apps = AppsOf(o);
                var canonical = CanonicalOf(o);
                ReviewItem Item(string kind, string why, List<ReviewSuggestion> s, List<string>? versions = null) =>
                    new(o.Id, f.Id, f.Name, o.Value, kind, why, apps, s, versions ?? []);

                if (chosen.TryGetValue(KeyOf(o), out var into) && into.Id != o.Id)
                {
                    items.Add(Item("dubblett", $"Samma som {into.Value}, bara skrivet på ett annat sätt.",
                        [new ReviewSuggestion(into.Value, $"{into.Value} ({Count(AppsOf(into).Count)})", IntoOptionId: into.Id)]));
                    continue;
                }
                if (o.EolProduct is not null) continue;
                if (fp is not null)
                {
                    if (p.Version is null)
                        items.Add(Item("okand", $"Inte en version av {fp}. Fältet följer {fp} på endoflife.date.", []));
                    else if (canonical is not null && canonical != o.Value)
                        items.Add(Item("namnet", $"Fältet följer {fp}, och värdet ska bara vara versionen.",
                            [new ReviewSuggestion(canonical, $"{canonical} (förslag)", fp, EndOfLife.DefaultRelease(fp, p.Version))]));
                    continue;
                }
                if (p.Product is null)
                {
                    items.Add(Item("okand", "Finns inte bland produkterna vi känner igen. Vanligt för egna och mindre kända produkter. Koppla för hand om den finns på endoflife.date.", []));
                    continue;
                }
                if (p.Second is { } second)
                {
                    var s = new List<ReviewSuggestion>();
                    if (canonical is not null)
                        s.Add(new ReviewSuggestion(canonical, $"{canonical} ({p.Product.Slug} {EndOfLife.DefaultRelease(p.Product.Slug, p.Version!)})",
                            p.Product.Slug, EndOfLife.DefaultRelease(p.Product.Slug, p.Version!)));
                    s.Add(new ReviewSuggestion(second.Display, $"{second.Display} (ange version per applikation)"));
                    items.Add(Item("tva", "Två tekniker i ett värde. Ett värde kan bara följa en produkt.", s));
                    continue;
                }
                if (p.Version is null)
                {
                    var versions = releases.TryGetValue(p.Product.Slug, out var rel)
                        ? rel.Where(r => !r.IsEol).Select(r => EndOfLife.Canonical(new EndOfLife.Parsed(p.Product, r.Name, "", null), false)!)
                            .Take(8).ToList()
                        : [];
                    foreach (var other in options.Where(x => x.Id != o.Id && parsed[x.Id].Product?.Slug == p.Product.Slug && parsed[x.Id].Version is not null))
                        if (!versions.Contains(other.Value)) versions.Add(other.Value);
                    items.Add(Item("version", "Versionen saknas. Utan version går det inte att veta när supporten upphör.", [], versions));
                    continue;
                }
                var release = EndOfLife.DefaultRelease(p.Product.Slug, p.Version);
                if (canonical is not null && canonical != o.Value)
                {
                    items.Add(Item("namnet", "Namnet följer inte stavningen som känns igen. Med förslaget kan värdet kopplas.",
                        [new ReviewSuggestion(canonical, $"{canonical} (förslag, {p.Product.Slug} {release})", p.Product.Slug, release)]));
                    continue;
                }
                items.Add(Item("koppla", $"Känns igen som {p.Product.Slug} {release} men är inte kopplat.",
                    [new ReviewSuggestion(o.Value, $"Koppla till {p.Product.Slug} {release}", p.Product.Slug, release)]));
            }
        }
        return items;
    }

    private static string Count(int n) => n == 1 ? "1 app" : $"{n} appar";
}
