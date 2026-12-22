using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// En kontaktperson i registret. HasSubstitute är sann när personen har en ersättare.
/// Role är alla roller som text ("Systemutvecklare, Mjukvaruarkitekt") och Roles samma roller var för sig (v1.37.3).
/// </summary>
public record ContactDto(int Id, string Name, string? Role, string? Organization, string? Email, string? Phone,
    int? SubstituteId, bool HasSubstitute, List<string> Roles)
{
    public static ContactDto From(Contact c) =>
        new(c.Id, c.Name, c.Role, c.Organization, c.Email, c.Phone, c.SubstituteId, c.SubstituteId is not null, Contacts.SplitRoles(c.Role));
}

/// <summary>Ett ställe där ett namn används, t.ex. Kind "Teamledare", Label "Team 1", Href "/team/team-1".</summary>
public record ContactUseDto(string Kind, string Label, string Href);

/// <summary>Var ett namn används. ContactId är null när namnet inte finns i kontaktregistret.</summary>
public record ContactUsageDto(string Name, int? ContactId, List<ContactUseDto> Uses);

/// <summary>
/// Kontaktregistret (v1.14). Teamledare, objektägare, beställare, ansvariga och applikationernas kontaktpersoner
/// sparas som text och kopplas till registret på namnet: stora och små bokstäver och extra mellanslag räknas lika.
/// Samma regel finns i frontend/src/utils/contacts.js.
/// </summary>
public static partial class Contacts
{
    public const int NameMaxLength = 120;
    public const int TextMaxLength = 120;
    public const int PhoneMaxLength = 40;
    public const int MaxBulk = 500;

    public const string EntityType = "Kontaktperson";

    [GeneratedRegex(@"^\+?[0-9][0-9 ()\-]{1,38}$")]
    private static partial Regex PhonePattern();

    /// <summary>
    /// En kontaktperson kan ha flera roller (v1.37.3, förslag #17). De sparas i samma fält, åtskilda med kommatecken,
    /// så att ingen migrering behövs och förra versionen visar dem som en vanlig text.
    /// </summary>
    public const string RoleSeparator = ", ";

    /// <summary>Rollerna var för sig, utan tomma och dubbletter (stora och små bokstäver räknas lika).</summary>
    public static List<string> SplitRoles(string? role) =>
        (role ?? "").Split(',').Select(ApplicationViews.Clean).OfType<string>().DistinctBy(r => r.ToLowerInvariant()).ToList();

    /// <summary>Rollerna som en text, eller null när det inte finns någon.</summary>
    public static string? JoinRoles(IEnumerable<string?>? roles)
    {
        var list = (roles ?? []).SelectMany(r => SplitRoles(r)).DistinctBy(r => r.ToLowerInvariant()).ToList();
        return list.Count == 0 ? null : string.Join(RoleSeparator, list);
    }

    /// <summary>Nyckeln som namn jämförs med.</summary>
    public static string Key(string? name) => (ApplicationViews.Clean(name) ?? "").ToLowerInvariant();

    public static bool IsPhone(string? s) => s is not null && s.Length <= PhoneMaxLength && PhonePattern().IsMatch(s);

    public record Cleaned(string Name, string? Role, string? Organization, string? Email, string? Phone);

    /// <summary>Kontrollerar och städar uppgifterna. Returnerar ett fel, eller de städade värdena.</summary>
    public static (string? Error, Cleaned? Value) Clean(string? name, string? role, string? organization, string? email, string? phone)
    {
        var n = ApplicationViews.Clean(name);
        if (n is null) return ("Kontaktpersonen måste ha ett namn.", null);
        if (n.Length > NameMaxLength) return ($"Namnet får vara högst {NameMaxLength} tecken.", null);
        var r = JoinRoles([role]);
        var o = ApplicationViews.Clean(organization);
        if (r is { Length: > TextMaxLength })
            return ($"{n}: rollerna får vara högst {TextMaxLength} tecken tillsammans.", null);
        if (o is { Length: > TextMaxLength })
            return ($"{n}: organisationen får vara högst {TextMaxLength} tecken.", null);
        var e = ApplicationViews.Clean(email);
        if (e is not null && !ApplicationViews.IsEmail(e)) return ($"E-postadressen för {n} ser inte rätt ut.", null);
        var p = ApplicationViews.Clean(phone);
        if (p is not null && !IsPhone(p)) return ($"Telefonnumret för {n} ser inte rätt ut. Använd siffror, mellanslag, + och -.", null);
        return (null, new Cleaned(n, r, o, e, p));
    }

    /// <summary>
    /// Kontrollerar ersättaren: den måste finnas, får inte vara personen själv och får inte ge en ring av ersättare
    /// (A ersätts av B som ersätts av A). all: alla kontaktpersoner per id, med de ersättare som gäller efter ändringen.
    /// </summary>
    public static string? SubstituteError(Contact self, int? substituteId, IReadOnlyDictionary<int, Contact> all)
    {
        if (substituteId is not { } sid) return null;
        if (!all.TryGetValue(sid, out var sub)) return "Ersättaren finns inte bland kontaktpersonerna.";
        if (self.Id != 0 && sid == self.Id) return "En kontaktperson kan inte vara sin egen ersättare.";
        if (self.Id == 0) return null;
        var chain = new List<string> { self.Name, sub.Name };
        var seen = new HashSet<int> { self.Id, sub.Id };
        for (var cur = sub; cur.SubstituteId is { } next; )
        {
            if (next == self.Id)
                return chain.Count == 2
                    ? $"{sub.Name} har redan {self.Name} som ersättare. Två personer kan inte vara varandras ersättare."
                    : $"Det blir en ring av ersättare: {string.Join(" → ", chain)} → {self.Name}. Välj någon annan.";
            if (!seen.Add(next) || !all.TryGetValue(next, out cur)) break;
            chain.Add(cur.Name);
        }
        return null;
    }

    /// <summary>Var namnen används: först alla i registret (även de som inte används), sedan övriga namn.</summary>
    public static async Task<List<ContactUsageDto>> UsageAsync(AppDbContext db, CancellationToken ct = default)
    {
        var contacts = await db.Contacts.AsNoTracking().ToListAsync(ct);
        var teams = await db.Teams.AsNoTracking().ToListAsync(ct);
        var objects = await db.Objects.AsNoTracking().ToListAsync(ct);
        var assignments = await db.Assignments.AsNoTracking()
            .Select(a => new { a.Id, a.Name, a.Requester, a.Responsible }).ToListAsync(ct);
        var appContacts = await db.ApplicationContacts.AsNoTracking()
            .Select(c => new { c.Name, c.Kind, c.SortOrder, App = c.Application!.Name, c.Application.Slug }).ToListAsync(ct);

        var map = new Dictionary<string, (string Name, int? Id, List<ContactUseDto> Uses)>();
        foreach (var c in contacts) map[Key(c.Name)] = (c.Name, c.Id, []);
        void Add(string? name, string kind, string label, string href)
        {
            var key = Key(name);
            if (key.Length == 0) return;
            if (!map.TryGetValue(key, out var entry)) map[key] = entry = (ApplicationViews.Clean(name)!, null, []);
            entry.Uses.Add(new ContactUseDto(kind, label, href));
        }

        foreach (var t in teams.OrderBy(t => t.SortOrder).ThenBy(t => t.Name)) Add(t.Lead, "Teamledare", t.Name, $"/team/{t.Slug}");
        foreach (var o in objects.OrderBy(o => o.Name, ApplicationViews.Swedish))
            Add(o.Owner, "Objektägare", o.Name, $"/uppdrag?q={Uri.EscapeDataString(o.Name)}");
        foreach (var a in assignments.OrderBy(a => a.Name, ApplicationViews.Swedish))
        {
            Add(a.Requester, "Beställare", a.Name, $"/uppdrag/{a.Id}");
            Add(a.Responsible, "Ansvarig", a.Name, $"/uppdrag/{a.Id}");
        }
        foreach (var c in appContacts.OrderBy(c => c.App, ApplicationViews.Swedish).ThenBy(c => c.Kind).ThenBy(c => c.SortOrder))
            Add(c.Name, c.Kind == ContactKind.It ? "Kontaktperson IT" : "Kontaktperson verksamheten", c.App, $"/applikationer/{c.Slug}");

        return map.Values
            .OrderBy(x => x.Id is null).ThenBy(x => x.Name, ApplicationViews.Swedish)
            .Select(x => new ContactUsageDto(x.Name, x.Id, x.Uses)).ToList();
    }

    /// <summary>
    /// Byter namn överallt där det gamla namnet används (teamledare, objektägare, beställare, ansvariga och
    /// applikationernas kontaktpersoner). Returnerar antalet ändrade ställen. Sparas vid nästa SaveChanges.
    /// </summary>
    public static async Task<int> RenameUsesAsync(AppDbContext db, string oldName, string newName, CancellationToken ct = default)
    {
        var key = Key(oldName);
        var newKey = Key(newName);
        bool Match(string? s) => s is not null && Key(s) == key && s != newName;
        var count = 0;

        foreach (var t in (await db.Teams.ToListAsync(ct)).Where(t => Match(t.Lead)))
        {
            t.Lead = newName;
            count++;
        }
        foreach (var o in (await db.Objects.ToListAsync(ct)).Where(o => Match(o.Owner)))
        {
            o.Owner = newName;
            count++;
        }
        foreach (var a in await db.Assignments.ToListAsync(ct))
        {
            if (Match(a.Requester)) { a.Requester = newName; count++; }
            if (Match(a.Responsible)) { a.Responsible = newName; count++; }
        }
        var appContacts = await db.ApplicationContacts.ToListAsync(ct);
        foreach (var c in appContacts.Where(c => Match(c.Name)).ToList())
        {
            // Står det nya namnet redan som kontaktperson av samma slag på applikationen räcker det med den raden.
            if (key != newKey && appContacts.Any(x => x != c && x.ApplicationId == c.ApplicationId && x.Kind == c.Kind && Key(x.Name) == newKey))
                db.ApplicationContacts.Remove(c);
            else c.Name = newName;
            count++;
        }
        return count;
    }

    /// <summary>"A", "A och B", "A, B och C".</summary>
    public static string ListText(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count <= 1 ? string.Join("", list) : $"{string.Join(", ", list[..^1])} och {list[^1]}";
    }

    public static string Places(int n) => n == 1 ? "ett ställe" : $"{n} ställen";
}
