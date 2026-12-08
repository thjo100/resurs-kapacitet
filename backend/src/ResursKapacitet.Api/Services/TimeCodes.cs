using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Tidkod som den visas i API:t. <see cref="Text"/> är koden som text: "71420 3120 0418" eller "71420 3120".</summary>
public record TimeCodeDto(int Id, string ProjKod, string VhtKod, string SpecKod, string? Label, bool IsDefault, string? Description = null)
{
    public string Text => TimeCodes.Text(ProjKod, VhtKod, SpecKod);

    public static TimeCodeDto From(AssignmentTimeCode c) => new(c.Id, c.ProjKod, c.VhtKod, c.SpecKod, c.Label, c.IsDefault, c.Description);
}

/// <summary>Grund-tidkoden på ett förvaltningsobjekt eller projekt (v1.12). SpecKod är tom text när den saknas.</summary>
public record BaseCodeDto(string ProjKod, string VhtKod, string SpecKod, string? Description)
{
    public string Text => TimeCodes.Text(ProjKod, VhtKod, SpecKod);

    public static BaseCodeDto? From(WorkObject? o) =>
        o?.ProjKod is { } p ? new(p, o.VhtKod ?? "", o.SpecKod ?? "", o.CodeDescription) : null;
}

/// <summary>
/// Grund-tidkoden från förvaltningsobjektet eller projektet (v1.12). Gäller för ett uppdrag som inte har en
/// egen tidkod, och visas märkt med objektet den kommer från.
/// </summary>
public record InheritedCodeDto(string ProjKod, string VhtKod, string SpecKod, string? Description, int ObjectId, string ObjectName,
    ObjectType ObjectType)
{
    public string Text => TimeCodes.Text(ProjKod, VhtKod, SpecKod);
}

/// <summary>Description (v1.12) är en valfri beskrivning av koden.</summary>
public record TimeCodeRequest(string? ProjKod, string? VhtKod, string? SpecKod, string? Label = null, bool IsDefault = false,
    string? Description = null);

/// <summary>
/// Tidkoder på uppdrag: ProjKod + VHTKod och ibland SpecKod. ProjKod kan ha bokstäver (994144IT), VHTKod och
/// SpecKod bara siffror. ProjKod och VHTKod behövs (SpecKod är valfri), och samma tidkod kan inte finnas på två
/// uppdrag. Koderna sparas som text så att nollor först (0418) behålls. Saknas SpecKod sparas den som tom text.
/// </summary>
public static partial class TimeCodes
{
    public const int PartMaxLength = 12;
    public const int LabelMaxLength = 40;
    /// <summary>Beskrivningen av en tidkod, av ett objekts grund-tidkod och av en applikations projektkod (v1.12).</summary>
    public const int DescriptionMaxLength = 500;
    public const int MaxPerAssignment = 10;

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex DigitsPattern();

    [GeneratedRegex("^[0-9A-Z]+$")]
    private static partial Regex ProjKodPattern();

    /// <summary>ProjKod sparas med versaler, så att 994144it och 994144IT blir samma kod.</summary>
    public static string CleanProjKod(string? value) => (value ?? "").Trim().ToUpperInvariant();

    /// <summary>Fritext som beskrivning: trimmad, med radbrytningar som \n. Tom text blir null.</summary>
    public static string? CleanDescription(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Replace("\r\n", "\n");

    /// <summary>Beskrivningarna, för att se om någon ändrats (ändringsloggen skriver bara att de ändrats).</summary>
    public static string Descriptions(IEnumerable<AssignmentTimeCode> codes) =>
        string.Join("\n", Ordered(codes).Where(c => c.Description is not null).Select(c => $"{Text(c)}: {c.Description}"));

    /// <summary>Koden som text, som sökningen matchar: "71420 3120 0418", utan SpecKod "71420 3120".</summary>
    public static string Text(string p, string v, string s) => s.Length == 0 ? $"{p} {v}" : $"{p} {v} {s}";

    public static string Text(AssignmentTimeCode c) => Text(c.ProjKod, c.VhtKod, c.SpecKod);

    /// <summary>Kort beskrivning för ändringsloggen: "71420 3120 0418 (Utveckling), 80115 3300 0614".</summary>
    public static string Describe(IEnumerable<AssignmentTimeCode> codes) =>
        string.Join(", ", Ordered(codes).Select(c => Text(c) + (c.Label is null ? "" : $" ({c.Label})")));

    /// <summary>Standardkoden först, sedan i ordning.</summary>
    public static IEnumerable<T> Ordered<T>(IEnumerable<T> codes) where T : AssignmentTimeCode =>
        codes.OrderByDescending(c => c.IsDefault).ThenBy(c => c.SortOrder).ThenBy(c => c.Id);

    public static List<TimeCodeDto> Dtos(IEnumerable<AssignmentTimeCode> codes) => Ordered(codes).Select(TimeCodeDto.From).ToList();

    public const string MissingParts = "ProjKod och VHTKod behövs. SpecKod är valfri.";

    /// <summary>
    /// Kontrollerar en del av tidkoden. Null om den är giltig. SpecKod får vara tom. ProjKod får ha bokstäver
    /// A–Z och ska ha gått genom <see cref="CleanProjKod"/> först.
    /// </summary>
    public static string? PartError(string name, string value)
    {
        if (value.Length == 0) return name == "SpecKod" ? null : MissingParts;
        if (name == "ProjKod")
        {
            if (!ProjKodPattern().IsMatch(value)) return $"ProjKod får bara innehålla siffror och bokstäver A–Z ({value}).";
            if (value.Length > PartMaxLength) return $"ProjKod får vara högst {PartMaxLength} tecken.";
            return null;
        }
        if (!DigitsPattern().IsMatch(value)) return $"{name} får bara innehålla siffror ({value}).";
        if (value.Length > PartMaxLength) return $"{name} får vara högst {PartMaxLength} siffror.";
        return null;
    }

    /// <summary>
    /// Kontrollerar applikationens egen projektkod (v1.12): samma regler som ProjKod i en tidkod. Värdet ska ha gått
    /// genom <see cref="CleanProjKod"/> först. Tomt värde betyder ingen projektkod.
    /// </summary>
    public static string? AppProjKodError(string value)
    {
        if (value.Length == 0) return null;
        if (!ProjKodPattern().IsMatch(value)) return $"Projektkoden får bara innehålla siffror och bokstäver A–Z ({value}).";
        if (value.Length > PartMaxLength) return $"Projektkoden får vara högst {PartMaxLength} tecken.";
        return null;
    }

    /// <summary>
    /// Projektkod och beskrivning för en applikation (v1.12). Null lämnar värdet orört (current),
    /// tom text tar bort det. En beskrivning kräver en projektkod.
    /// </summary>
    public static (string? ProjKod, string? Description, string? Error) CleanProjKodFields(
        string? projKod, string? description, string? currentProjKod, string? currentDescription)
    {
        var pk = projKod is null ? currentProjKod : CleanProjKod(projKod) is { Length: > 0 } p ? p : null;
        if (pk is not null && AppProjKodError(pk) is { } error) return (null, null, error);
        var text = description is null ? currentDescription : CleanDescription(description);
        // Tas projektkoden bort följer beskrivningen med, om inte en ny beskrivning skickas.
        if (pk is null && description is null) text = null;
        if (text is { Length: > DescriptionMaxLength })
            return (null, null, $"Beskrivningen av projektkoden får vara högst {DescriptionMaxLength} tecken.");
        if (pk is null && text is not null) return (null, null, "Ange projektkoden som beskrivningen gäller.");
        return (pk, text, null);
    }

    /// <summary>
    /// Grund-tidkoden för ett uppdrag utan egen tidkod (v1.12). Kräver att uppdragets tidkoder och objekt är laddade.
    /// </summary>
    public static InheritedCodeDto? Inherited(Assignment a) => Inherited(a, a.Object);

    /// <summary>Som ovan, när objektet är hämtat för sig.</summary>
    public static InheritedCodeDto? Inherited(Assignment a, WorkObject? o) =>
        a.TimeCodes.Count == 0 && BaseCodeDto.From(o) is { } c
            ? new(c.ProjKod, c.VhtKod, c.SpecKod, c.Description, o!.Id, o.Name, o.Type)
            : null;

    /// <summary>Grund-tidkoden som text för ändringsloggen, eller null.</summary>
    public static string? BaseText(WorkObject o) => BaseCodeDto.From(o)?.Text;

    /// <summary>
    /// Sätter grund-tidkoden på ett förvaltningsobjekt eller projekt (v1.12). Null lämnar den orörd, och en helt tom
    /// kod tar bort den. Samma regler som en tidkod på ett uppdrag: ProjKod och VHTKod behövs, SpecKod är valfri.
    /// En beskrivning kräver en kod. Returnerar ett felmeddelande, och då ändras ingenting.
    /// </summary>
    public static string? ApplyBase(WorkObject o, TimeCodeRequest? r)
    {
        if (r is null) return null;
        var p = CleanProjKod(r.ProjKod);
        var v = (r.VhtKod ?? "").Trim();
        var s = (r.SpecKod ?? "").Trim();
        var description = CleanDescription(r.Description);
        if (p.Length == 0 && v.Length == 0 && s.Length == 0)
        {
            if (description is not null) return "Ange grund-tidkoden som beskrivningen gäller.";
            (o.ProjKod, o.VhtKod, o.SpecKod, o.CodeDescription) = (null, null, null, null);
            return null;
        }
        if ((PartError("ProjKod", p) ?? PartError("VHTKod", v) ?? PartError("SpecKod", s)) is { } err) return $"Grund-tidkoden: {err}";
        if (description is { Length: > DescriptionMaxLength })
            return $"Beskrivningen av grund-tidkoden får vara högst {DescriptionMaxLength} tecken.";
        (o.ProjKod, o.VhtKod, o.SpecKod, o.CodeDescription) = (p, v, s, description);
        return null;
    }

    /// <summary>
    /// Rensar och kontrollerar tidkoder från ett formulär eller en fil. Helt tomma rader hoppas över.
    /// Exakt en blir standard: den första som är markerad, annars den första.
    /// </summary>
    public static (List<AssignmentTimeCode> Codes, string? Error) Clean(IEnumerable<TimeCodeRequest>? requests)
    {
        var result = new List<AssignmentTimeCode>();
        foreach (var r in requests ?? [])
        {
            var p = CleanProjKod(r.ProjKod);
            var v = (r.VhtKod ?? "").Trim();
            var s = (r.SpecKod ?? "").Trim();
            var label = string.IsNullOrWhiteSpace(r.Label) ? null : r.Label.Trim();
            var description = CleanDescription(r.Description);
            if (p.Length == 0 && v.Length == 0 && s.Length == 0 && label is null && description is null) continue;
            if ((PartError("ProjKod", p) ?? PartError("VHTKod", v) ?? PartError("SpecKod", s)) is { } err) return ([], err);
            if (label is { Length: > LabelMaxLength }) return ([], $"Benämningen får vara högst {LabelMaxLength} tecken.");
            if (description is { Length: > DescriptionMaxLength })
                return ([], $"Beskrivningen av tidkoden {Text(p, v, s)} får vara högst {DescriptionMaxLength} tecken.");
            if (result.Any(c => c.ProjKod == p && c.VhtKod == v && c.SpecKod == s))
                return ([], $"Tidkoden {Text(p, v, s)} finns två gånger.");
            result.Add(new AssignmentTimeCode
            {
                ProjKod = p, VhtKod = v, SpecKod = s, Label = label, IsDefault = r.IsDefault, SortOrder = result.Count + 1,
                Description = description,
            });
        }
        if (result.Count > MaxPerAssignment) return ([], $"Högst {MaxPerAssignment} tidkoder per uppdrag.");
        var first = result.FirstOrDefault(c => c.IsDefault) ?? result.FirstOrDefault();
        foreach (var c in result) c.IsDefault = c == first;
        return (result, null);
    }

    /// <summary>Felmeddelande om någon av koderna redan hör till ett annat uppdrag.</summary>
    public static async Task<string?> ConflictAsync(AppDbContext db, int assignmentId, IEnumerable<AssignmentTimeCode> codes)
    {
        foreach (var c in codes)
        {
            var other = await db.TimeCodes.AsNoTracking()
                .Where(x => x.ProjKod == c.ProjKod && x.VhtKod == c.VhtKod && x.SpecKod == c.SpecKod && x.AssignmentId != assignmentId)
                .Select(x => x.Assignment!.Name).FirstOrDefaultAsync();
            if (other is not null)
                return $"Tidkoden {Text(c)} används redan av {other}. En tidkod kan bara höra till ett uppdrag.";
        }
        return null;
    }

    /// <summary>
    /// Ersätter uppdragets tidkoder. Befintliga rader med samma kod uppdateras på plats, så att en kod som
    /// finns kvar aldrig tas bort och läggs till i samma sparning (koderna är unika i databasen).
    /// </summary>
    public static void Replace(AppDbContext db, Assignment a, List<AssignmentTimeCode> wanted)
    {
        foreach (var old in a.TimeCodes.ToList())
        {
            var keep = wanted.FirstOrDefault(w => w.ProjKod == old.ProjKod && w.VhtKod == old.VhtKod && w.SpecKod == old.SpecKod);
            if (keep is null)
            {
                a.TimeCodes.Remove(old);
                db.TimeCodes.Remove(old);
                continue;
            }
            old.Label = keep.Label;
            old.Description = keep.Description;
            old.IsDefault = keep.IsDefault;
            old.SortOrder = keep.SortOrder;
            wanted.Remove(keep);
        }
        foreach (var w in wanted) a.TimeCodes.Add(w);
    }

    /// <summary>Tidkoder per uppdrag, standardkoden först.</summary>
    public static async Task<Dictionary<int, List<TimeCodeDto>>> ByAssignmentAsync(AppDbContext db, CancellationToken ct = default)
    {
        var all = await db.TimeCodes.AsNoTracking().ToListAsync(ct);
        return all.GroupBy(c => c.AssignmentId).ToDictionary(g => g.Key, g => Dtos(g));
    }
}
