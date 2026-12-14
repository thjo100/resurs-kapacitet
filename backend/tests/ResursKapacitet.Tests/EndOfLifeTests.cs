using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Tolkningen av fältvärden och svaren från endoflife.date (v1.24).</summary>
public class EndOfLifeParseTests
{
    [Theory]
    [InlineData("Vue3", "vue", "3", "")]
    [InlineData("Vue 3", "vue", "3", "")]
    [InlineData(".net core 3.1", "dotnet", "3.1", "")]
    [InlineData(".NET 8", "dotnet", "8", "")]
    [InlineData("AngularJS", "angularjs", "1", "")]
    [InlineData("Angular 17", "angular", "17", "")]
    [InlineData("React 18", "react", "18", "")]
    public void Kända_värden_tolkas(string value, string product, string version, string extra)
    {
        var p = EndOfLife.Parse(value);
        Assert.Equal(product, p.Product?.Slug);
        Assert.Equal(version, p.Version);
        Assert.Equal(extra, p.Extra);
    }

    [Fact]
    public void Fältets_produkt_och_specialfall()
    {
        // Node-version följer nodejs: värdet är bara versionen.
        var node = EndOfLife.Parse("v20.x", "nodejs");
        Assert.Equal("nodejs", node.Product?.Slug);
        Assert.Equal("20", node.Version);
        Assert.Equal("", node.Extra);
        Assert.Equal("22", EndOfLife.Parse("Node 22", "nodejs").Version);

        // Två tekniker i ett värde.
        var java = EndOfLife.Parse("Java 21 (Spring Boot)");
        Assert.Equal("spring-boot", java.Second?.Slug);
        Assert.NotNull(java.Product);
        Assert.Equal("21", java.Version);

        // JavaScript är inte Java, och något okänt blir otolkat.
        Assert.Null(EndOfLife.Parse("JavaScript").Product);
        Assert.Null(EndOfLife.Parse("Hemmabygge 2").Product);

        // Version saknas.
        Assert.Null(EndOfLife.Parse("Vue").Version);
    }

    [Fact]
    public void Föreslagna_namn_och_versioner()
    {
        Assert.Equal(".NET 8", EndOfLife.Canonical(EndOfLife.Parse(".net8"), false));
        Assert.Equal(".NET Core 3.1", EndOfLife.Canonical(EndOfLife.Parse("dotnet core 3.1"), false));
        Assert.Equal("Vue 3", EndOfLife.Canonical(EndOfLife.Parse("vue3"), false));
        Assert.Equal("AngularJS", EndOfLife.Canonical(EndOfLife.Parse("angularjs"), false));
        Assert.Equal("20", EndOfLife.Canonical(EndOfLife.Parse("v20.x", "nodejs"), true));

        Assert.Equal("8.0", EndOfLife.DefaultRelease("dotnet", "8"));
        Assert.Equal("3.1", EndOfLife.DefaultRelease("dotnet", "3.1"));
        Assert.Equal("22", EndOfLife.DefaultRelease("nodejs", "22"));

        var releases = new List<EolRelease>
        {
            new("8.0", null, null, true, new DateOnly(2026, 11, 10), true, null),
            new("22", null, null, true, new DateOnly(2027, 4, 30), false, null),
        };
        Assert.Equal("8.0", EndOfLife.MatchRelease(releases, "8")?.Name);
        Assert.Equal("22", EndOfLife.MatchRelease(releases, "22.0")?.Name);
        Assert.Null(EndOfLife.MatchRelease(releases, "9"));

        Assert.True(EndOfLife.IsValidProduct("spring-boot"));
        Assert.False(EndOfLife.IsValidProduct("../admin"));
        Assert.False(EndOfLife.IsValidProduct(""));
    }

    [Fact]
    public void Svaren_läses_i_både_nya_och_gamla_formatet()
    {
        var v1 = EndOfLife.ParseProduct("dotnet", FakeEndOfLife.Product("dotnet", ".NET",
            ("10.0", "2028-11-14", false), ("8.0", "2026-11-10", true)));
        Assert.Equal(".NET", v1.Label);
        Assert.Equal(2, v1.Releases.Count);
        Assert.Equal(new DateOnly(2028, 11, 14), v1.Releases[0].EolFrom);
        Assert.True(v1.Releases[1].IsEol);

        var v0 = EndOfLife.ParseProduct("vue", """[{"cycle":"3","eol":"2030-01-01","lts":false},{"cycle":"2","eol":true}]""");
        Assert.Equal(new DateOnly(2030, 1, 1), v0.Releases[0].EolFrom);
        Assert.True(v0.Releases[1].IsEol);
        Assert.Null(v0.Releases[1].EolFrom);

        var list = EndOfLife.ParseProducts("""{"result":[{"name":"dotnet","label":".NET","aliases":["dotnetcore"]},{"name":"vue","label":"Vue"}]}""");
        Assert.Equal(["dotnet", "vue"], list.Select(p => p.Name));
        Assert.Equal(["dotnetcore"], list[0].Aliases);
    }

    [Fact]
    public void Värden_att_se_över_räknas_fram()
    {
        var field = new ApplicationField { Id = 1, Name = "Ramverk", Type = ApplicationFieldType.Lista };
        string[] values = [".NET 8", ".net8", "Vue", "Java 21 (Spring Boot)", "Hemmabygge", ".NET 10"];
        for (var i = 0; i < values.Length; i++)
            field.Options.Add(new ApplicationFieldOption { Id = i + 1, Value = values[i], SortOrder = i + 1, FieldId = 1 });
        field.Options.First(o => o.Value == ".NET 10").EolProduct = "dotnet";
        var apps = new List<OptionReview.AppValue> { new(1, ".net8", 7, "Kassan"), new(1, "Vue", 8, "Portalen") };

        var items = OptionReview.Compute([field], apps, []);
        string KindOf(string v) => items.First(i => i.Value == v).Kind;
        Assert.Equal("dubblett", KindOf(".net8"));
        Assert.Equal(".NET 8", items.First(i => i.Value == ".net8").Suggestions[0].Value);
        Assert.Equal("version", KindOf("Vue"));
        Assert.Equal("tva", KindOf("Java 21 (Spring Boot)"));
        Assert.Equal("okand", KindOf("Hemmabygge"));
        Assert.Equal("koppla", KindOf(".NET 8"));
        // Kopplade värden behöver inget.
        Assert.DoesNotContain(items, i => i.Value == ".NET 10");

        // Satt för hand med flit: syns inte längre.
        field.Options.First(o => o.Value == "Hemmabygge").EolIgnore = true;
        Assert.DoesNotContain(OptionReview.Compute([field], apps, []), i => i.Value == "Hemmabygge");

        // Fält utan teknik (Ja/Nej) hoppas över.
        var container = new ApplicationField { Id = 2, Name = "Container", Type = ApplicationFieldType.Lista };
        container.Options.Add(new ApplicationFieldOption { Id = 20, Value = "Ja", FieldId = 2 });
        container.Options.Add(new ApplicationFieldOption { Id = 21, Value = "Nej", FieldId = 2 });
        Assert.Empty(OptionReview.Compute([container], [], []));
    }
}

/// <summary>Ett låtsat endoflife.date. Down gör att det inte svarar, Products bestämmer svaren.</summary>
public class FakeEndOfLife : HttpMessageHandler
{
    public bool Down { get; set; }
    public int Calls { get; private set; }

    public Dictionary<string, string> Products { get; } = new()
    {
        ["dotnet"] = Product("dotnet", ".NET", ("10.0", "2028-11-14", false), ("9.0", "2026-11-10", true),
            ("8.0", "2026-11-12", true), ("3.1", "2022-12-13", true)),
        ["nodejs"] = Product("nodejs", "Node.js", ("24", "2028-04-30", false), ("22", "2027-04-30", false),
            ("20", "2026-04-30", true), ("18", "2025-04-30", true)),
        ["vue"] = Product("vue", "Vue", ("3", null, false), ("2", "2023-12-31", true)),
        ["angularjs"] = Product("angularjs", "AngularJS", ("1", "2021-12-31", true)),
        ["react"] = Product("react", "React", ("19", null, false), ("18", null, false)),
    };

    public static string Product(string name, string label, params (string Name, string? Eol, bool IsEol)[] releases) =>
        JsonSerializer.Serialize(new
        {
            schema_version = "1.2.0",
            result = new
            {
                name, label,
                releases = releases.Select(r => new { name = r.Name, label = r.Name, isLts = false, eolFrom = r.Eol, isEol = r.IsEol }),
            },
        });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        if (Down) throw new HttpRequestException("nere");
        var path = request.RequestUri!.AbsolutePath;
        string? body = null;
        if (path == "/api/v1/products")
            body = JsonSerializer.Serialize(new { result = Products.Keys.Select(k => new { name = k, label = k, aliases = Array.Empty<string>() }) });
        else if (path.StartsWith("/api/v1/products/") && Products.TryGetValue(path["/api/v1/products/".Length..], out var p))
            body = p;
        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}

/// <summary>Testservern med det låtsade endoflife.date i stället för det riktiga.</summary>
public class EolApiFactory : ApiFactory
{
    public FakeEndOfLife Fake { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s =>
            s.AddHttpClient<EndOfLifeClient>().ConfigurePrimaryHttpMessageHandler(() => Fake));
    }
}

public abstract class EolTestBase(EolApiFactory factory)
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected EolApiFactory Factory => factory;

    protected HttpClient Anon() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    protected async Task<HttpClient> Login(string user, string password)
    {
        var c = Anon();
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = user, password })).EnsureSuccessStatusCode();
        return c;
    }

    protected Task<HttpClient> Admin() => Login("admin", "hemligt1");
    protected Task<HttpClient> Planner() => Login("planerare", "planerare");

    protected static async Task<JsonElement> Get(HttpClient c, string url)
    {
        var res = await c.GetAsync(url);
        Assert.True(res.IsSuccessStatusCode, $"{url}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    protected static async Task<JsonElement> Send(HttpClient c, HttpMethod method, string url, object? body,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        var res = await c.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) });
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == expected, $"{method} {url}: {(int)res.StatusCode} {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    protected static JsonElement ByName(JsonElement list, string name, string prop = "name") =>
        list.EnumerateArray().First(x => x.GetProperty(prop).GetString() == name);

    protected async Task<JsonElement> Option(HttpClient c, string field, string value) =>
        ByName(ByName(await Get(c, "/api/applications/fields"), field).GetProperty("options"), value, "value");
}

/// <summary>Knappen Hämta från endoflife.date och sammanfattningen efteråt (v1.24).</summary>
public class EndOfLifeSyncTests(EolApiFactory factory) : EolTestBase(factory), IClassFixture<EolApiFactory>
{
    [Fact]
    public async Task Hämtningen_uppdaterar_datum_sparar_sammanfattningen_och_tål_att_tjänsten_är_nere()
    {
        var admin = await Admin();

        // Bara admin får hämta och se status.
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).PostAsync("/api/applications/endoflife/sync", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/applications/endoflife/status")).StatusCode);

        var before = await Get(admin, "/api/applications/endoflife/status");
        Assert.Equal(JsonValueKind.Null, before.GetProperty("lastRun").ValueKind);
        Assert.Equal(8, before.GetProperty("linked").GetInt32());

        // .NET 8 har fått ett nytt datum på endoflife.date (12 nov i stället för 10 nov). Resten är som förut.
        var status = await Send(admin, HttpMethod.Post, "/api/applications/endoflife/sync", null);
        var result = status.GetProperty("lastResult");
        Assert.Equal("Administratör", status.GetProperty("lastRunBy").GetString());
        Assert.Equal(8, result.GetProperty("checked").GetInt32());
        Assert.Equal(4, result.GetProperty("products").GetInt32());
        Assert.Equal(1, result.GetProperty("newDates").GetInt32());
        Assert.Equal(7, result.GetProperty("unchanged").GetInt32());
        Assert.Equal(0, result.GetProperty("failed").GetInt32());
        var change = result.GetProperty("changes")[0];
        Assert.Equal(".NET 8", change.GetProperty("label").GetString());
        Assert.Equal("2026-11-10", change.GetProperty("from").GetString());
        Assert.Equal("2026-11-12", change.GetProperty("to").GetString());

        var net8 = await Option(admin, "Ramverk", ".NET 8");
        Assert.Equal("2026-11-12", net8.GetProperty("supportEndsOn").GetString());
        Assert.Equal("2026-11-10", net8.GetProperty("eolPreviousEndsOn").GetString());
        Assert.NotEqual(JsonValueKind.Null, net8.GetProperty("eolChangedAt").ValueKind);
        Assert.Equal("dotnet 8.0", net8.GetProperty("eolRef").GetString());

        // Ändringsloggen har en läsbar rad.
        var log = await Get(admin, "/api/changes?take=5");
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("summary").GetString()!
            .StartsWith("Livscykeln hämtades från endoflife.date: 8 värden kontrollerade, 1 nytt datum"));

        // Sammanfattningen finns kvar vid nästa visning.
        var again = await Get(admin, "/api/applications/endoflife/status");
        Assert.Equal(1, again.GetProperty("lastResult").GetProperty("newDates").GetInt32());

        // Tjänsten är nere: inget ändras, och felen räknas.
        Factory.Fake.Down = true;
        try
        {
            var down = (await Send(admin, HttpMethod.Post, "/api/applications/endoflife/sync", null)).GetProperty("lastResult");
            Assert.Equal(8, down.GetProperty("failed").GetInt32());
            Assert.Equal(0, down.GetProperty("newDates").GetInt32());
            Assert.Contains("Datumet från förra hämtningen gäller", down.GetProperty("errors")[0].GetProperty("reason").GetString());
            Assert.Equal("2026-11-12", (await Option(admin, "Ramverk", ".NET 8")).GetProperty("supportEndsOn").GetString());
        }
        finally { Factory.Fake.Down = false; }

        // Behåll det gamla datumet: värdet pausas och hämtas inte längre.
        var id = net8.GetProperty("id").GetInt32();
        await Send(admin, HttpMethod.Post, $"/api/applications/endoflife/keep/{id}", null);
        var kept = await Option(admin, "Ramverk", ".NET 8");
        Assert.Equal("2026-11-10", kept.GetProperty("supportEndsOn").GetString());
        Assert.True(kept.GetProperty("eolPaused").GetBoolean());

        var paused = (await Send(admin, HttpMethod.Post, "/api/applications/endoflife/sync", null)).GetProperty("lastResult");
        Assert.Equal(1, paused.GetProperty("paused").GetInt32());
        Assert.Equal(7, paused.GetProperty("checked").GetInt32());
        Assert.Equal(0, paused.GetProperty("newDates").GetInt32());
        Assert.Equal("2026-11-10", (await Option(admin, "Ramverk", ".NET 8")).GetProperty("supportEndsOn").GetString());
    }
}

/// <summary>Koppla värden, ta över datum, fältets produkt och att se över värden (v1.24).</summary>
public class EndOfLifeLinkTests(EolApiFactory factory) : EolTestBase(factory), IClassFixture<EolApiFactory>
{
    private static object Req(JsonElement o, string? supportEndsOn = null) => new
    {
        id = o.GetProperty("id").GetInt32(),
        value = o.GetProperty("value").GetString(),
        lifecycle = o.GetProperty("lifecycle").GetString(),
        supportEndsOn = supportEndsOn ?? (o.GetProperty("supportEndsOn").ValueKind == JsonValueKind.Null ? null : o.GetProperty("supportEndsOn").GetString()),
    };

    [Fact]
    public async Task Ett_värde_kopplas_och_får_datumet_direkt()
    {
        var admin = await Admin();
        var react = await Option(admin, "JS-ramverk (Frontend)", "React 18");
        Assert.Equal(JsonValueKind.Null, react.GetProperty("eolRef").ValueKind);
        Assert.Equal("koppla", react.GetProperty("issue").GetString());

        // Okänd produkt stoppas.
        await Send(admin, HttpMethod.Post, "/api/applications/endoflife/link",
            new { optionId = react.GetProperty("id").GetInt32(), product = "../x" }, HttpStatusCode.BadRequest);

        var res = await Send(admin, HttpMethod.Post, "/api/applications/endoflife/link",
            new { optionId = react.GetProperty("id").GetInt32(), product = "react", release = "18" });
        var linked = ByName(res.GetProperty("field").GetProperty("options"), "React 18", "value");
        Assert.Equal("react 18", linked.GetProperty("eolRef").GetString());
        Assert.NotEqual(JsonValueKind.Null, linked.GetProperty("eolSyncedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, linked.GetProperty("issue").ValueKind);

        // Produktlistan och en produkts versioner.
        var products = await Get(admin, "/api/applications/endoflife/products?q=vu");
        Assert.Equal("vue", products.GetProperty("products")[0].GetProperty("name").GetString());
        var vue = await Get(admin, "/api/applications/endoflife/products/vue");
        Assert.Equal(["3", "2"], vue.GetProperty("releases").EnumerateArray().Select(r => r.GetProperty("name").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/applications/endoflife/products/finnsinte")).StatusCode);

        // Ta bort kopplingen.
        var off = await Send(admin, HttpMethod.Post, "/api/applications/endoflife/link",
            new { optionId = react.GetProperty("id").GetInt32(), product = "" });
        Assert.Equal(JsonValueKind.Null, ByName(off.GetProperty("field").GetProperty("options"), "React 18", "value").GetProperty("eolRef").ValueKind);
    }

    [Fact]
    public async Task Admin_tar_över_ett_hämtat_datum_genom_att_ändra_det()
    {
        var admin = await Admin();
        var field = ByName(await Get(admin, "/api/applications/fields"), "Ramverk");
        var id = field.GetProperty("id").GetInt32();
        var options = field.GetProperty("options").EnumerateArray()
            .Select(o => o.GetProperty("value").GetString() == ".NET 10" ? Req(o, "2029-01-01") : Req(o)).ToList();
        var saved = await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { options });
        var net10 = ByName(saved.GetProperty("options"), ".NET 10", "value");
        Assert.True(net10.GetProperty("eolPaused").GetBoolean());
        Assert.Equal("2029-01-01", net10.GetProperty("supportEndsOn").GetString());
        var log = await Get(admin, "/api/changes?take=5");
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("summary").GetString()!.Contains("sätts för hand"));
    }

    [Fact]
    public async Task Fältets_produkt_kopplar_alla_versioner()
    {
        var admin = await Admin();
        var node = ByName(await Get(admin, "/api/applications/fields"), "Node-version");
        Assert.Equal("nodejs", node.GetProperty("eolProduct").GetString());
        Assert.Equal("nodejs 22", ByName(node.GetProperty("options"), "22", "value").GetProperty("eolRef").GetString());

        // Ogiltig produkt stoppas, tom text tar bort den.
        var id = node.GetProperty("id").GetInt32();
        await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { name = "Node-version", eolProduct = "Node JS" },
            HttpStatusCode.BadRequest);
        var off = await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { name = "Node-version", eolProduct = "" });
        Assert.Equal(JsonValueKind.Null, off.GetProperty("eolProduct").ValueKind);
        Assert.Equal(JsonValueKind.Null, ByName(off.GetProperty("options"), "22", "value").GetProperty("eolRef").ValueKind);
        var on = await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { name = "Node-version", eolProduct = "nodejs" });
        var n22 = ByName(on.GetProperty("options"), "22", "value");
        Assert.Equal("nodejs 22", n22.GetProperty("eolRef").GetString());
        Assert.NotEqual(JsonValueKind.Null, n22.GetProperty("eolSyncedAt").ValueKind);
    }

    [Fact]
    public async Task Värden_slås_ihop_och_byter_namn()
    {
        var admin = await Admin();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).GetAsync("/api/applications/fields/review")).StatusCode);

        // Ett konstigt namn läggs till och används av en applikation.
        var field = ByName(await Get(admin, "/api/applications/fields"), "JS-ramverk (Frontend)");
        var id = field.GetProperty("id").GetInt32();
        var options = field.GetProperty("options").EnumerateArray().Select(o => Req(o))
            .Append(new { id = (int?)null, value = (string?)"vue3", lifecycle = (string?)"Aktuell", supportEndsOn = (string?)null })
            .Append(new { id = (int?)null, value = (string?)"Vue", lifecycle = (string?)"Aktuell", supportEndsOn = (string?)null })
            .ToList<object>();
        await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { options });

        var review = await Get(admin, "/api/applications/fields/review");
        var vue3 = ByName(review, "vue3", "value");
        Assert.Equal("dubblett", vue3.GetProperty("kind").GetString());
        var into = vue3.GetProperty("suggestions")[0];
        Assert.Equal("Vue 3", into.GetProperty("value").GetString());
        Assert.Equal("version", ByName(review, "Vue", "value").GetProperty("kind").GetString());
        Assert.Equal("tva", ByName(review, "Java 21 (Spring Boot)", "value").GetProperty("kind").GetString());

        // Slå ihop vue3 med Vue 3.
        var merged = await Send(admin, HttpMethod.Post, "/api/applications/fields/review/apply", new
        {
            optionId = vue3.GetProperty("optionId").GetInt32(), action = "merge", intoOptionId = into.GetProperty("intoOptionId").GetInt32(),
        });
        Assert.Contains("vue3", merged.GetProperty("text").GetString());
        Assert.DoesNotContain(merged.GetProperty("items").EnumerateArray(), i => i.GetProperty("value").GetString() == "vue3");

        // Byt namn på Vue, och markera ett värde som satt för hand med flit.
        var vue = ByName(merged.GetProperty("items"), "Vue", "value").GetProperty("optionId").GetInt32();
        var renamed = await Send(admin, HttpMethod.Post, "/api/applications/fields/review/apply",
            new { optionId = vue, action = "rename", value = "Vue 3.5" });
        Assert.Equal("Vue heter nu Vue 3.5", renamed.GetProperty("text").GetString());
        var java = ByName(renamed.GetProperty("items"), "Java 21 (Spring Boot)", "value").GetProperty("optionId").GetInt32();
        var ignored = await Send(admin, HttpMethod.Post, "/api/applications/fields/review/apply",
            new { optionId = java, action = "ignore" });
        Assert.DoesNotContain(ignored.GetProperty("items").EnumerateArray(), i => i.GetProperty("value").GetString() == "Java 21 (Spring Boot)");

        var log = await Get(admin, "/api/changes?take=10");
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("summary").GetString()!.Contains("Vue heter nu Vue 3.5"));
    }
}
