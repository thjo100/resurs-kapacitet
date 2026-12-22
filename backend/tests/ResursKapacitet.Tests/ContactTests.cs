using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResursKapacitet.Tests;

/// <summary>Kontaktregistret med ersättare (Admin › Kontaktpersoner), v1.14.</summary>
public class ContactTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private HttpClient Anon() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    // Inloggningen är begränsad till tio försök i minuten, så inloggade klienter återanvänds.
    private static readonly Dictionary<(ApiFactory, string), HttpClient> Clients = [];

    private async Task<HttpClient> Login(string user, string password)
    {
        lock (Clients)
            if (Clients.TryGetValue((factory, user), out var cached)) return cached;
        var c = Anon();
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = user, password })).EnsureSuccessStatusCode();
        lock (Clients) Clients[(factory, user)] = c;
        return c;
    }

    private Task<HttpClient> Admin() => Login("admin", "hemligt1");
    private Task<HttpClient> Planner() => Login("planerare", "planerare");
    private Task<HttpClient> Member() => Login("kalle", "kalle");

    private static async Task<JsonElement> Get(HttpClient c, string url)
    {
        var res = await c.GetAsync(url);
        Assert.True(res.IsSuccessStatusCode, $"{url}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<JsonElement> Send(HttpClient c, HttpMethod method, string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var res = await c.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) });
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == expected, $"{method} {url}: {(int)res.StatusCode} {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<int> Create(HttpClient c, object body) =>
        (await Send(c, HttpMethod.Post, "/api/contacts", body)).GetProperty("contact").GetProperty("id").GetInt32();

    private static JsonElement ByName(JsonElement list, string name) =>
        list.EnumerateArray().First(x => x.GetProperty("name").GetString() == name);

    private static string? Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static async Task<JsonElement> Contact(HttpClient c, int id) =>
        (await Get(c, "/api/contacts")).EnumerateArray().First(x => x.GetProperty("id").GetInt32() == id);

    [Fact]
    public async Task Demodata_har_en_kontaktperson_med_ersättare_i_planeringen()
    {
        var p = await Get(Anon(), "/api/planning");
        var contacts = p.GetProperty("contacts");
        var karin = ByName(contacts, "Karin Holm");
        var maria = ByName(contacts, "Maria Lund");
        Assert.True(karin.GetProperty("hasSubstitute").GetBoolean());
        Assert.Equal(maria.GetProperty("id").GetInt32(), karin.GetProperty("substituteId").GetInt32());
        Assert.Equal("Objektägare", Str(karin, "role"));
        Assert.False(maria.GetProperty("hasSubstitute").GetBoolean());

        // Samma lista finns för sig, sorterad på namn.
        var list = (await Get(Anon(), "/api/contacts")).EnumerateArray().Select(x => Str(x, "name")).ToList();
        Assert.Contains("Karin Holm", list);
        Assert.True(list.IndexOf("Karin Holm") < list.IndexOf("Maria Lund"));
    }

    [Fact]
    public async Task Bara_planerare_och_admin_ändrar_kontaktpersoner()
    {
        await Send(Anon(), HttpMethod.Post, "/api/contacts", new { name = "Anonym Testsson" }, HttpStatusCode.Unauthorized);
        await Send(await Member(), HttpMethod.Post, "/api/contacts", new { name = "Medlem Testsson" }, HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Member()).GetAsync("/api/contacts/usage")).StatusCode);

        var id = await Create(await Planner(), new { name = "  Pia   Kontakt ", role = "Beställare", email = "pia@exempel.se", phone = "+46 70-123 45 67" });
        var created = await Contact(Anon(), id);
        Assert.Equal("Pia Kontakt", Str(created, "name"));
        Assert.Equal("+46 70-123 45 67", Str(created, "phone"));

        // Samma namn med andra bokstäver räknas som samma person.
        await Send(await Admin(), HttpMethod.Post, "/api/contacts", new { name = "pia kontakt" }, HttpStatusCode.Conflict);
        await Send(await Admin(), HttpMethod.Post, "/api/contacts", new { name = "" }, HttpStatusCode.BadRequest);
        await Send(await Admin(), HttpMethod.Post, "/api/contacts", new { name = "Fel Epost", email = "inte-en-adress" }, HttpStatusCode.BadRequest);
        await Send(await Admin(), HttpMethod.Post, "/api/contacts", new { name = "Fel Telefon", phone = "ring mig" }, HttpStatusCode.BadRequest);

        var log = await Get(await Admin(), "/api/changes?entityType=Kontaktperson");
        Assert.Contains(log.EnumerateArray(), x => Str(x, "summary") == "Kontaktpersonen Pia Kontakt lades till");
    }

    [Fact]
    public async Task En_kontaktperson_kan_ha_flera_roller()
    {
        var c = await Planner();
        var id = await Create(c, new { name = "Roll Rollsson", roles = new[] { " Systemutvecklare ", "Mjukvaruarkitekt", "systemutvecklare", "" } });
        var created = await Contact(Anon(), id);
        // Dubbletter och tomma tas bort. Texten fungerar också i förra versionen.
        Assert.Equal("Systemutvecklare, Mjukvaruarkitekt", Str(created, "role"));
        Assert.Equal(["Systemutvecklare", "Mjukvaruarkitekt"], created.GetProperty("roles").EnumerateArray().Select(x => x.GetString()).ToList());

        // Den gamla formen med en text fungerar fortfarande.
        await Send(c, HttpMethod.Put, $"/api/contacts/{id}", new { name = "Roll Rollsson", role = "Objektägare" });
        Assert.Equal(["Objektägare"], (await Contact(Anon(), id)).GetProperty("roles").EnumerateArray().Select(x => x.GetString()).ToList());

        // Inga roller alls.
        await Send(c, HttpMethod.Put, $"/api/contacts/{id}", new { name = "Roll Rollsson", roles = Array.Empty<string>() });
        Assert.Null(Str(await Contact(Anon(), id), "role"));

        // Rollerna får vara högst 120 tecken tillsammans.
        await Send(c, HttpMethod.Put, $"/api/contacts/{id}", new { name = "Roll Rollsson", roles = new[] { new string('a', 70), new string('b', 70) } },
            HttpStatusCode.BadRequest);

        var log = await Get(await Admin(), "/api/changes?entityType=Kontaktperson");
        Assert.Contains(log.EnumerateArray(), x => (Str(x, "summary") ?? "").StartsWith("Kontaktpersonen Roll Rollsson ändrades: Roller"));
    }

    [Fact]
    public async Task Ersättaren_väljs_med_kryssrutan_och_kan_inte_gå_i_ring()
    {
        var c = await Planner();
        var a = await Create(c, new { name = "Ring A" });
        var b = await Create(c, new { name = "Ring B" });
        var d = await Create(c, new { name = "Ring C" });

        // Kryssrutan utan vald ersättare.
        await Send(c, HttpMethod.Put, $"/api/contacts/{a}", new { name = "Ring A", hasSubstitute = true }, HttpStatusCode.BadRequest);
        // Sig själv.
        await Send(c, HttpMethod.Put, $"/api/contacts/{a}", new { name = "Ring A", hasSubstitute = true, substituteId = a }, HttpStatusCode.BadRequest);
        // En som inte finns.
        await Send(c, HttpMethod.Put, $"/api/contacts/{a}", new { name = "Ring A", hasSubstitute = true, substituteId = 99999 }, HttpStatusCode.BadRequest);

        var saved = await Send(c, HttpMethod.Put, $"/api/contacts/{a}", new { name = "Ring A", hasSubstitute = true, substituteId = b });
        Assert.Equal(b, saved.GetProperty("contact").GetProperty("substituteId").GetInt32());
        await Send(c, HttpMethod.Put, $"/api/contacts/{b}", new { name = "Ring B", hasSubstitute = true, substituteId = d });

        // A → B → C → A blir en ring, och B → A gör A och B till varandras ersättare.
        var ring = await Send(c, HttpMethod.Put, $"/api/contacts/{d}", new { name = "Ring C", hasSubstitute = true, substituteId = a }, HttpStatusCode.BadRequest);
        Assert.Contains("ring", Str(ring, "detail"));
        var mutual = await Send(c, HttpMethod.Put, $"/api/contacts/{b}", new { name = "Ring B", hasSubstitute = true, substituteId = a }, HttpStatusCode.BadRequest);
        Assert.Contains("varandras", Str(mutual, "detail"));

        // Utan kryss tas ersättaren bort, även om ett id skickas med.
        await Send(c, HttpMethod.Put, $"/api/contacts/{a}", new { name = "Ring A", hasSubstitute = false, substituteId = b });
        var cleared = await Contact(c, a);
        Assert.False(cleared.GetProperty("hasSubstitute").GetBoolean());
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("substituteId").ValueKind);

        var log = await Get(await Admin(), "/api/changes?entityType=Kontaktperson");
        Assert.Contains(log.EnumerateArray(), x => Str(x, "summary") == "Kontaktpersonen Ring A ändrades: Ersättare: Ring B → –");
    }

    [Fact]
    public async Task Nytt_namn_slår_igenom_överallt_där_kontaktpersonen_används()
    {
        var admin = await Admin();
        var c = await Planner();
        var id = await Create(c, new { name = "Gustav Gammal" });

        var team = await Send(admin, HttpMethod.Post, "/api/teams", new { name = "Team Namnbyte", lead = "Gustav Gammal" });
        await Send(admin, HttpMethod.Post, "/api/objects", new { name = "Objekt Namnbyte", owner = "gustav gammal" });
        var asg = await Send(c, HttpMethod.Post, "/api/assignments", new { name = "Uppdrag Namnbyte", requester = "Gustav Gammal", responsible = "Gustav  Gammal" });
        await Send(c, HttpMethod.Post, "/api/applications", new
        {
            name = "App Namnbyte",
            contacts = new object[] { new { kind = "It", name = "Gustav Gammal", role = "Drift" }, new { kind = "Verksamhet", name = "Gustav Gammal" } },
        });

        // Användningen listas per namn.
        var usage = await Get(c, "/api/contacts/usage");
        var uses = ByName(usage, "Gustav Gammal").GetProperty("uses").EnumerateArray()
            .Select(u => $"{Str(u, "kind")}: {Str(u, "label")}").ToList();
        Assert.Contains("Teamledare: Team Namnbyte", uses);
        Assert.Contains("Objektägare: Objekt Namnbyte", uses);
        Assert.Contains("Beställare: Uppdrag Namnbyte", uses);
        Assert.Contains("Ansvarig: Uppdrag Namnbyte", uses);
        Assert.Contains("Kontaktperson IT: App Namnbyte", uses);
        Assert.Contains("Kontaktperson verksamheten: App Namnbyte", uses);

        var saved = await Send(c, HttpMethod.Put, $"/api/contacts/{id}", new { name = "Gustav Ny" });
        Assert.Equal(6, saved.GetProperty("renamed").GetInt32());
        Assert.Contains("6 ställen", Str(saved, "message"));

        var p = await Get(c, "/api/planning");
        Assert.Equal("Gustav Ny", Str(ByName(p.GetProperty("teams"), "Team Namnbyte"), "lead"));
        Assert.Equal("Gustav Ny", Str(ByName(p.GetProperty("objects"), "Objekt Namnbyte"), "owner"));
        var a = ByName(p.GetProperty("assignments"), "Uppdrag Namnbyte");
        Assert.Equal("Gustav Ny", Str(a, "requester"));
        Assert.Equal("Gustav Ny", Str(a, "responsible"));
        var app = await Get(c, "/api/applications/page/app-namnbyte");
        Assert.All(app.GetProperty("contacts").EnumerateArray(), x => Assert.Equal("Gustav Ny", Str(x, "name")));
        // Rollen på applikationen är kvar.
        Assert.Contains(app.GetProperty("contacts").EnumerateArray(), x => Str(x, "role") == "Drift");
        Assert.DoesNotContain(await Get(c, "/api/contacts/usage") is var after ? after.EnumerateArray() : default,
            x => Str(x, "name") == "Gustav Gammal");

        var log = await Get(admin, "/api/changes?entityType=Kontaktperson");
        Assert.Contains(log.EnumerateArray(), x => Str(x, "summary")!.StartsWith("Kontaktpersonen Gustav Ny ändrades: Namn: Gustav Gammal → Gustav Ny (namnet ändrades på 6 ställen"));
        Assert.True(team.GetProperty("id").GetInt32() > 0);
    }

    [Fact]
    public async Task Borttagen_ersättare_tas_bort_från_den_som_ersattes_och_namnen_står_kvar()
    {
        var admin = await Admin();
        var c = await Planner();
        var absent = await Create(c, new { name = "Frida Frånvarande" });
        var sub = await Create(c, new { name = "Sven Ersättare" });
        await Send(c, HttpMethod.Put, $"/api/contacts/{absent}", new { name = "Frida Frånvarande", hasSubstitute = true, substituteId = sub });
        await Send(c, HttpMethod.Post, "/api/assignments", new { name = "Uppdrag Frida", requester = "Frida Frånvarande" });

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/contacts/{sub}")).StatusCode);
        Assert.False((await Contact(c, absent)).GetProperty("hasSubstitute").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/contacts/{absent}")).StatusCode);
        var p = await Get(c, "/api/planning");
        Assert.Equal("Frida Frånvarande", Str(ByName(p.GetProperty("assignments"), "Uppdrag Frida"), "requester"));
        // Namnet finns kvar i användningen, men inte i registret.
        var usage = ByName(await Get(c, "/api/contacts/usage"), "Frida Frånvarande");
        Assert.Equal(JsonValueKind.Null, usage.GetProperty("contactId").ValueKind);

        var log = await Get(admin, "/api/changes?entityType=Kontaktperson");
        Assert.Contains(log.EnumerateArray(), x => Str(x, "summary") == "Kontaktpersonen Sven Ersättare togs bort. Frida Frånvarande har inte längre någon ersättare");
    }

    [Fact]
    public async Task Namn_som_används_kan_läggas_till_i_registret_på_en_gång()
    {
        var c = await Planner();
        var usage = await Get(c, "/api/contacts/usage");
        // Per Ström finns i registret, teamledaren Sara Nilsson inte.
        Assert.NotEqual(JsonValueKind.Null, ByName(usage, "Per Ström").GetProperty("contactId").ValueKind);
        Assert.Equal(JsonValueKind.Null, ByName(usage, "Sara Nilsson").GetProperty("contactId").ValueKind);

        var r = await Send(c, HttpMethod.Post, "/api/contacts/bulk", new { names = new[] { "Sara Nilsson", "per ström", "Sara  Nilsson", " " } });
        Assert.Equal(1, r.GetProperty("added").GetInt32());
        Assert.Equal(["Sara Nilsson"], r.GetProperty("names").EnumerateArray().Select(x => x.GetString() ?? "").ToArray());
        Assert.NotEqual(JsonValueKind.Null, ByName(await Get(c, "/api/contacts/usage"), "Sara Nilsson").GetProperty("contactId").ValueKind);
    }

    [Fact]
    public async Task Sökningen_hittar_kontaktpersoner_och_deras_ersättare()
    {
        var c = await Planner();
        await Create(c, new { name = "Olle Oanvänd", role = "Säkerhetssamordnare", organization = "IT-säkerhet" });

        var hits = (await Get(Anon(), "/api/search?q=Olle Oanvänd")).GetProperty("groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("items").EnumerateArray()).ToList();
        var olle = hits.First(h => Str(h, "title") == "Olle Oanvänd");
        Assert.Equal("Kontaktperson", Str(olle, "badge"));
        Assert.Contains("Säkerhetssamordnare", Str(olle, "sub"));

        // Söker man på ersättaren hittas också den som ersätts.
        var maria = (await Get(Anon(), "/api/search?q=Maria Lund")).GetProperty("groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("items").EnumerateArray()).ToList();
        var karin = maria.First(h => Str(h, "title") == "Karin Holm");
        Assert.Equal("ersättare", Str(karin, "field"));
    }

    [Fact]
    public async Task Kontaktpersonerna_följer_med_i_json_och_kan_läsas_in_igen()
    {
        var admin = await Admin();
        var ds = await Get(admin, "/api/export/dataset.json");
        var karin = ByName(ds.GetProperty("contacts"), "Karin Holm");
        Assert.Equal("Maria Lund", Str(karin, "substitute"));

        // Ersättaren kan stå efter den den ersätter i filen.
        const string doc = """
        { "contacts": [
            { "name": "Json Frånvarande", "role": "Objektägare", "substitute": "Json Ersättare" },
            { "name": "Json Ersättare", "email": "ersattare@exempel.se" }
        ] }
        """;
        var r = await (await admin.PostAsync("/api/import/json?dryRun=false", new StringContent(doc, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(0, r.GetProperty("errors").GetArrayLength());
        Assert.Equal(2, r.GetProperty("newContacts").GetInt32());
        var list = await Get(admin, "/api/contacts");
        Assert.Equal(ByName(list, "Json Ersättare").GetProperty("id").GetInt32(),
            ByName(list, "Json Frånvarande").GetProperty("substituteId").GetInt32());

        // Fält som saknas lämnas orörda, tom ersättare tar bort den.
        const string update = """{ "contacts": [ { "name": "json frånvarande", "substitute": "" } ] }""";
        await admin.PostAsync("/api/import/json?dryRun=false", new StringContent(update, System.Text.Encoding.UTF8, "application/json"));
        var after = ByName(await Get(admin, "/api/contacts"), "Json Frånvarande");
        Assert.Equal("Objektägare", Str(after, "role"));
        Assert.False(after.GetProperty("hasSubstitute").GetBoolean());

        const string bad = """
        { "contacts": [
            { "name": "Json Ring A", "substitute": "Json Ring B" },
            { "name": "Json Ring B", "substitute": "Json Ring A" },
            { "name": "Json Okänd", "substitute": "Finns Inte" }
        ] }
        """;
        var b = await (await admin.PostAsync("/api/import/json?dryRun=false", new StringContent(bad, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.False(b.GetProperty("applied").GetBoolean());
        var errors = b.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains(errors, e => e!.Contains("går i ring"));
        Assert.Contains(errors, e => e!.Contains("'Finns Inte' finns inte"));
        Assert.DoesNotContain((await Get(admin, "/api/contacts")).EnumerateArray(), x => Str(x, "name") == "Json Ring A");
    }
}
