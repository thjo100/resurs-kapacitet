using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResursKapacitet.Api.Services;

/// <summary>En version av en produkt på endoflife.date (v1.24).</summary>
public record EolRelease(string Name, string? Label, DateOnly? ReleaseDate, bool IsLts, DateOnly? EolFrom, bool IsEol,
    DateOnly? EoasFrom);

/// <summary>En produkt på endoflife.date med sina versioner, nyaste först.</summary>
public record EolProduct(string Name, string Label, List<EolRelease> Releases);

/// <summary>En rad i produktlistan på endoflife.date.</summary>
public record EolProductRef(string Name, string Label, List<string> Aliases);

/// <summary>
/// Klient mot endoflife.date (v1.24). Öppet API utan nyckel. Webbläsaren pratar aldrig med endoflife.date,
/// allt går via servern. Anropen görs bara när admin trycker Hämta eller kopplar ett värde.
/// </summary>
public class EndOfLifeClient(HttpClient http)
{
    public const string BaseUrl = "https://endoflife.date/api/v1/";

    public async Task<string> GetProductJsonAsync(string product, CancellationToken ct = default)
    {
        if (!EndOfLife.IsValidProduct(product)) throw new ArgumentException("Ogiltigt produktnamn.", nameof(product));
        return await GetAsync($"products/{product}", ct);
    }

    public Task<string> GetProductsJsonAsync(CancellationToken ct = default) => GetAsync("products", ct);

    private async Task<string> GetAsync(string path, CancellationToken ct)
    {
        using var res = await http.GetAsync(BaseUrl + path, ct);
        if ((int)res.StatusCode == 404) throw new EndOfLifeNotFoundException();
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadAsStringAsync(ct);
    }
}

public class EndOfLifeNotFoundException() : Exception("Finns inte på endoflife.date.");

/// <summary>Kända produkter, tolkning av fältvärden och matchning mot versioner på endoflife.date (v1.24).</summary>
public static partial class EndOfLife
{
    public const string ProductsCacheKey = "_products";

    /// <summary>
    /// Kända produkter: produktnamnet på endoflife.date, namnet vi visar och andra stavningar. Listan används för
    /// att föreslå koppling och bättre namn. Den kan byggas ut, men allt går också att koppla för hand.
    /// </summary>
    public record KnownProduct(string Slug, string Display, string[] Aliases, string? DefaultRelease = null);

    public static readonly KnownProduct[] Known =
    [
        new("dotnet", ".NET", [".NET", ".NET Core", "dotnet", "dotnet core", "net core", "netcore", "ASP.NET Core"]),
        new("dotnetfx", ".NET Framework", [".NET Framework", "net framework", "netfx", "dotnetfx", "dotnet framework"]),
        new("nodejs", "Node", ["Node", "Node.js", "nodejs", "node js"]),
        new("vue", "Vue", ["Vue", "Vue.js", "vuejs"]),
        new("angularjs", "AngularJS", ["AngularJS", "Angular.js", "Angular JS"], "1"),
        new("angular", "Angular", ["Angular"]),
        new("react", "React", ["React", "React.js", "reactjs"]),
        new("spring-boot", "Spring Boot", ["Spring Boot", "springboot", "spring-boot"]),
        new("eclipse-temurin", "Java", ["Java", "OpenJDK", "Temurin", "Eclipse Temurin", "JDK"]),
        new("mssqlserver", "SQL Server", ["SQL Server", "MSSQL", "MS SQL", "Microsoft SQL Server"]),
        new("postgresql", "PostgreSQL", ["PostgreSQL", "Postgres"]),
        new("mysql", "MySQL", ["MySQL"]),
        new("python", "Python", ["Python"]),
        new("php", "PHP", ["PHP"]),
        new("django", "Django", ["Django"]),
        new("laravel", "Laravel", ["Laravel"]),
        new("kubernetes", "Kubernetes", ["Kubernetes", "k8s"]),
        new("redis", "Redis", ["Redis"]),
        new("nginx", "nginx", ["nginx"]),
        new("jquery", "jQuery", ["jQuery"]),
        new("nextjs", "Next.js", ["Next.js", "nextjs"]),
        new("nuxt", "Nuxt", ["Nuxt", "Nuxt.js", "nuxtjs"]),
        new("ruby", "Ruby", ["Ruby"]),
        new("go", "Go", ["Go", "Golang"]),
    ];

    private static readonly (string Squashed, KnownProduct Product)[] Aliases = Known
        .SelectMany(p => p.Aliases.Select(a => (Squash(a), p)))
        .OrderByDescending(a => a.Item1.Length).ToArray();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,79}$")]
    private static partial Regex ProductPattern();

    public static bool IsValidProduct(string? product) => product is not null && ProductPattern().IsMatch(product);

    public static KnownProduct? KnownBySlug(string? slug) => Known.FirstOrDefault(p => p.Slug == slug);

    /// <summary>Gemener utan mellanslag, bindestreck och understreck: "Vue 3" och "vue3" blir lika.</summary>
    public static string Squash(string value) =>
        new(value.Trim().ToLowerInvariant().Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '_').ToArray());

    [GeneratedRegex(@"^v?(\d+(?:\.\d+)*)(?:\.x)?(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^(.*?)\s*\((.*)\)\s*$")]
    private static partial Regex ParenPattern();

    /// <summary>
    /// Ett fältvärde tolkat (v1.24). Product: känd produkt, eller null. Version: versionen ur värdet ("8", "3.1"),
    /// eller null. Extra: text efter versionen som inte går att tolka. Second: en andra produkt i värdet, t.ex.
    /// "Java 21 (Spring Boot)".
    /// </summary>
    public record Parsed(KnownProduct? Product, string? Version, string Extra, KnownProduct? Second);

    /// <summary>Tolkar ett värde. Har fältet en produkt är värdet en version, gärna med produktens namn före.</summary>
    public static Parsed Parse(string value, string? fieldProduct = null)
    {
        var main = value.Trim();
        KnownProduct? second = null;
        if (ParenPattern().Match(main) is { Success: true } paren)
        {
            main = paren.Groups[1].Value;
            second = FindAlias(Squash(paren.Groups[2].Value)).Product;
        }
        var squashed = Squash(main);
        KnownProduct? product;
        string rest;
        if (fieldProduct is not null)
        {
            var known = KnownBySlug(fieldProduct);
            var (p, r) = FindAlias(squashed);
            product = known ?? new KnownProduct(fieldProduct, fieldProduct, []);
            rest = p is not null && (known is null || p.Slug == known.Slug) ? r : squashed;
        }
        else (product, rest) = FindAlias(squashed);

        if (product is null) return new Parsed(null, null, squashed, second);
        if (rest.Length == 0) return new Parsed(product, product.DefaultRelease, "", second);
        var m = VersionPattern().Match(rest);
        if (!m.Success) return new Parsed(product, null, rest, second);
        return new Parsed(product, m.Groups[1].Value, m.Groups[2].Value, second);
    }

    private static (KnownProduct? Product, string Remainder) FindAlias(string squashed)
    {
        foreach (var (alias, product) in Aliases)
            if (squashed.StartsWith(alias, StringComparison.Ordinal))
            {
                var rest = squashed[alias.Length..];
                // "Java" ska inte träffa "JavaScript": efter namnet kommer en version eller inget.
                if (rest.Length == 0 || char.IsDigit(rest[0]) || rest[0] is 'v' or '.') return (product, rest.TrimStart('.'));
            }
        return (null, squashed);
    }

    /// <summary>
    /// Värdet som vi föreslår: ".NET 8", ".NET Core 3.1", "Vue 3". Har fältet en produkt är det bara versionen ("22").
    /// </summary>
    public static string? Canonical(Parsed p, bool fieldHasProduct)
    {
        if (p.Product is null || p.Version is null) return p.Product is { DefaultRelease: not null } d && !fieldHasProduct ? d.Display : null;
        if (fieldHasProduct) return p.Version;
        if (p.Product.DefaultRelease is not null && p.Version == p.Product.DefaultRelease) return p.Product.Display;
        if (p.Product.Slug == "dotnet")
        {
            var major = int.TryParse(p.Version.Split('.')[0], out var mj) ? mj : 0;
            if (major is > 0 and < 5) return $".NET Core {p.Version}";
            return $".NET {TrimZero(p.Version)}";
        }
        return $"{p.Product.Display} {p.Version}";
    }

    private static string TrimZero(string v) => v.EndsWith(".0", StringComparison.Ordinal) ? v[..^2] : v;

    /// <summary>Versionen på endoflife.date när vi inte har listan: .NET 8 är "8.0", annars som den står.</summary>
    public static string DefaultRelease(string product, string version) =>
        product == "dotnet" && !version.Contains('.') ? version + ".0" : version;

    /// <summary>Versionen i listan som motsvarar värdets version: "8" hittar "8.0", "22.0" hittar "22".</summary>
    public static EolRelease? MatchRelease(IEnumerable<EolRelease> releases, string version)
    {
        var list = releases.ToList();
        return list.FirstOrDefault(r => r.Name == version)
               ?? list.FirstOrDefault(r => r.Name == version + ".0")
               ?? list.FirstOrDefault(r => r.Name + ".0" == version)
               ?? list.FirstOrDefault(r => string.Equals(r.Name, version, StringComparison.OrdinalIgnoreCase));
    }

    // ---------------- Tolkning av svaren ----------------

    /// <summary>Läser en produkt ur svaret från /api/v1/products/{produkt}. Tål också det äldre formatet (en lista).</summary>
    public static EolProduct ParseProduct(string product, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Array) return new EolProduct(product, product, ParseV0(root));
        var result = root.TryGetProperty("result", out var r) ? r : root;
        var label = Str(result, "label") ?? Str(result, "name") ?? product;
        var releases = new List<EolRelease>();
        if (result.TryGetProperty("releases", out var rel) && rel.ValueKind == JsonValueKind.Array)
            foreach (var x in rel.EnumerateArray())
            {
                var name = Str(x, "name");
                if (name is null) continue;
                var eolFrom = Date(x, "eolFrom");
                var isEol = Bool(x, "isEol") ?? (eolFrom is { } d && d <= Lifecycles.Today);
                releases.Add(new EolRelease(name, Str(x, "label"), Date(x, "releaseDate"), Bool(x, "isLts") ?? false,
                    eolFrom, isEol, Date(x, "eoasFrom")));
            }
        return new EolProduct(Str(result, "name") ?? product, label, releases);
    }

    private static List<EolRelease> ParseV0(JsonElement root)
    {
        var list = new List<EolRelease>();
        foreach (var x in root.EnumerateArray())
        {
            var name = Str(x, "cycle");
            if (name is null) continue;
            DateOnly? eolFrom = null;
            var isEol = false;
            if (x.TryGetProperty("eol", out var eol))
            {
                if (eol.ValueKind == JsonValueKind.String) eolFrom = ParseDate(eol.GetString());
                else if (eol.ValueKind == JsonValueKind.True) isEol = true;
            }
            if (eolFrom is { } d && d <= Lifecycles.Today) isEol = true;
            var lts = x.TryGetProperty("lts", out var l) && (l.ValueKind == JsonValueKind.True || l.ValueKind == JsonValueKind.String);
            list.Add(new EolRelease(name, null, Date(x, "releaseDate"), lts, eolFrom, isEol, null));
        }
        return list;
    }

    /// <summary>Läser produktlistan ur svaret från /api/v1/products.</summary>
    public static List<EolProductRef> ParseProducts(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var list = root.ValueKind == JsonValueKind.Array ? root : root.TryGetProperty("result", out var r) ? r : default;
        var products = new List<EolProductRef>();
        if (list.ValueKind != JsonValueKind.Array) return products;
        foreach (var x in list.EnumerateArray())
        {
            if (x.ValueKind == JsonValueKind.String) { products.Add(new EolProductRef(x.GetString()!, x.GetString()!, [])); continue; }
            var name = Str(x, "name");
            if (name is null) continue;
            var aliases = x.TryGetProperty("aliases", out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
                : [];
            products.Add(new EolProductRef(name, Str(x, "label") ?? name, aliases));
        }
        return products;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean() : null;

    private static DateOnly? Date(JsonElement e, string name) => ParseDate(Str(e, name));

    private static DateOnly? ParseDate(string? s) =>
        s is not null && DateOnly.TryParseExact(s.Length >= 10 ? s[..10] : s, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d) ? d : null;
}
