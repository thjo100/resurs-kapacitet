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

/// <summary>
/// Label är tidkodens beskrivning, en del av koden som i tidrapporten (hette benämning före v1.14.2).
/// Description (v1.12) är en valfri anteckning om koden, t.ex. vad som ska rapporteras på den.
/// </summary>
public record TimeCodeRequest(string? ProjKod, string? VhtKod, string? SpecKod, string? Label = null, bool IsDefault = false,
    string? Description = null);

/// <summary>
/// Tidkoder på uppdrag: ProjKod + VHTKod och ibland SpecKod. Alla delar får ha siffror och bokstäver A–Z (994144IT,
/// 31A0) och sparas med versaler (v1.12.1). ProjKod och VHTKod behövs (SpecKod är valfri), och samma tidkod kan inte
/// finnas på två uppdrag. På samma uppdrag kan en tidkod finnas flera gånger med olika beskrivning (v1.14.1), t.ex.
/// Del 1 och Del 2. Koderna sparas som text så att nollor först (0418) behålls. Saknas SpecKod sparas den som tom text.
/// </summary>
public static partial class TimeCodes
{
    public const int PartMaxLength = 12;
    public const int LabelMaxLength = 40;
    /// <summary>Beskrivningen av en tidkod, av ett objekts grund-tidkod och av en applikations projektkod (v1.12).</summary>
    public const int DescriptionMaxLength = 500;
    public const int MaxPerAssignment = 10;

    [GeneratedRegex("^[0-9A-Z]+$")]
    private static partial Regex PartPattern();

    /// <summary>
    /// En del av en tidkod (ProjKod, VHTKod eller SpecKod) och applikationens projektkod sparas med versaler, så att
    /// 994144it och 994144IT blir samma kod.
    /// </summary>
    public static string CleanPart(string? value) => (value ?? "").Trim().ToUpperInvariant();

    /// <summary>Fritext som beskrivning: trimmad, med radbrytningar som \n. Tom text blir null.</summary>
    public static string? CleanDescription(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Replace("\r\n", "\n");

    /// <summary>Beskrivningarna, för att se om någon ändrats (ändringsloggen skriver bara att de ändrats).</summary>
    public static string Descriptions(IEnumerable<AssignmentTimeCode> codes) =>
        string.Join("\n", Ordered(codes).Where(c => c.Description is not null).Select(c => $"{Text(c)}: {c.Description}"));

    /// <summary>Koden som text, som sökningen matchar: "71420 3120 0418", utan SpecKod "71420 3120".</summary>
    public static string Text(string p, string v, string s) => s.Length == 0 ? $"{p} {v}" : $"{p} {v} {s}";

    public static string Text(AssignmentTimeCode c) => Text(c.ProjKod, c.VhtKod, c.SpecKod);

    /// <summary>Samma ProjKod, VHTKod och SpecKod.</summary>
    public static bool SameCode(AssignmentTimeCode a, AssignmentTimeCode b) =>
        a.ProjKod == b.ProjKod && a.VhtKod == b.VhtKod && a.SpecKod == b.SpecKod;

    /// <summary>
    /// Samma kod och samma beskrivning, utan hänsyn till versaler. En tidkod kan finnas flera gånger på ett uppdrag
    /// om beskrivningen skiljer (v1.14.1), men inte två gånger med samma beskrivning eller utan beskrivning.
    /// </summary>
    public static bool SameRow(AssignmentTimeCode a, AssignmentTimeCode b) =>
        SameCode(a, b) && string.Equals(a.Label ?? "", b.Label ?? "", StringComparison.OrdinalIgnoreCase);

    /// <summary>Kort beskrivning för ändringsloggen: "71420 3120 0418 (Utveckling), 80115 3300 0614".</summary>
    public static string Describe(IEnumerable<AssignmentTimeCode> codes) =>
        string.Join(", ", Ordered(codes).Select(c => Text(c) + (c.Label is null ? "" : $" ({c.Label})")));

    /// <summary>Standardkoden först, sedan i ordning.</summary>
    public static IEnumerable<T> Ordered<T>(IEnumerable<T> codes) where T : AssignmentTimeCode =>
        codes.OrderByDescending(c => c.IsDefault).ThenBy(c => c.SortOrder).ThenBy(c => c.Id);

    public static List<TimeCodeDto> Dtos(IEnumerable<AssignmentTimeCode> codes) => Ordered(codes).Select(TimeCodeDto.From).ToList();

    public const string MissingParts = "ProjKod och VHTKod behövs. SpecKod är valfri.";

    /// <summary>
    /// Kontrollerar en del av tidkoden. Null om den är giltig. SpecKod får vara tom. Alla delar får ha siffror och
    /// bokstäver A–Z (v1.12.1), och värdet ska ha gått genom <see cref="CleanPart"/> först.
    /// </summary>
    public static string? PartError(string name, string value)
    {
        if (value.Length == 0) return name == "SpecKod" ? null : MissingParts;
        if (!PartPattern().IsMatch(value)) return $"{name} får bara innehålla siffror och bokstäver A–Z ({value}).";
        if (value.Length > PartMaxLength) return $"{name} får vara högst {PartMaxLength} tecken.";
        return null;
    }

    /// <summary>
    /// Kontrollerar applikationens egen projektkod (v1.12): samma regler som ProjKod i en tidkod. Värdet ska ha gått
    /// genom <see cref="CleanPart"/> först. Tomt värde betyder ingen projektkod.
    /// </summary>
    public static string? AppProjKodError(string value)
    {
        if (value.Length == 0) return null;
        if (!PartPattern().IsMatch(value)) return $"Projektkoden får bara innehålla siffror och bokstäver A–Z ({value}).";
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
        var pk = projKod is null ? currentProjKod : CleanPart(projKod) is { Length: > 0 } p ? p : null;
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
    /// En anteckning kräver en kod. Returnerar ett felmeddelande, och då ändras ingenting.
    /// </summary>
    public static string? ApplyBase(WorkObject o, TimeCodeRequest? r)
    {
        if (r is null) return null;
        var p = CleanPart(r.ProjKod);
        var v = CleanPart(r.VhtKod);
        var s = CleanPart(r.SpecKod);
        var description = CleanDescription(r.Description);
        if (p.Length == 0 && v.Length == 0 && s.Length == 0)
        {
            if (description is not null) return "Ange grund-tidkoden som anteckningen gäller.";
            (o.ProjKod, o.VhtKod, o.SpecKod, o.CodeDescription) = (null, null, null, null);
            return null;
        }
        if ((PartError("ProjKod", p) ?? PartError("VHTKod", v) ?? PartError("SpecKod", s)) is { } err) return $"Grund-tidkoden: {err}";
        if (description is { Length: > DescriptionMaxLength })
            return $"Anteckningen om grund-tidkoden får vara högst {DescriptionMaxLength} tecken.";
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
            var p = CleanPart(r.ProjKod);
            var v = CleanPart(r.VhtKod);
            var s = CleanPart(r.SpecKod);
            var label = string.IsNullOrWhiteSpace(r.Label) ? null : r.Label.Trim();
            var description = CleanDescription(r.Description);
            if (p.Length == 0 && v.Length == 0 && s.Length == 0 && label is null && description is null) continue;
            if ((PartError("ProjKod", p) ?? PartError("VHTKod", v) ?? PartError("SpecKod", s)) is { } err) return ([], err);
            if (label is { Length: > LabelMaxLength }) return ([], $"Beskrivningen får vara högst {LabelMaxLength} tecken.");
            if (description is { Length: > DescriptionMaxLength })
                return ([], $"Anteckningen om tidkoden {Text(p, v, s)} får vara högst {DescriptionMaxLength} tecken.");
            var code = new AssignmentTimeCode
            {
                ProjKod = p, VhtKod = v, SpecKod = s, Label = label, IsDefault = r.IsDefault, SortOrder = result.Count + 1,
                Description = description,
            };
            if (result.Any(c => SameRow(c, code))) return ([], DuplicateError(code));
            result.Add(code);
        }
        if (result.Count > MaxPerAssignment) return ([], $"Högst {MaxPerAssignment} tidkoder per uppdrag.");
        var first = result.FirstOrDefault(c => c.IsDefault) ?? result.FirstOrDefault();
        foreach (var c in result) c.IsDefault = c == first;
        return (result, null);
    }

    /// <summary>Samma tidkod två gånger på ett uppdrag med samma beskrivning, eller utan beskrivning.</summary>
    public static string DuplicateError(AssignmentTimeCode c) =>
        $"Tidkoden {Text(c)} finns två gånger" + (c.Label is null ? "." : $" med beskrivningen {c.Label}.") +
        " Ge raderna olika beskrivning om koden ska finnas flera gånger.";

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
    /// Ersätter uppdragets tidkoder. Befintliga rader uppdateras på plats, så att en kod som finns kvar behåller
    /// sitt id. Först paras rader med samma kod och beskrivning ihop, sedan rader med samma kod (beskrivningen ändrades).
    /// </summary>
    public static void Replace(AppDbContext db, Assignment a, List<AssignmentTimeCode> wanted)
    {
        var left = new List<AssignmentTimeCode>();
        foreach (var old in Ordered(a.TimeCodes).ToList())
        {
            if (wanted.FirstOrDefault(w => SameRow(w, old)) is { } same) Keep(old, same);
            else left.Add(old);
        }
        foreach (var old in left)
        {
            if (wanted.FirstOrDefault(w => SameCode(w, old)) is { } renamed) Keep(old, renamed);
            else
            {
                a.TimeCodes.Remove(old);
                db.TimeCodes.Remove(old);
            }
        }
        foreach (var w in wanted) a.TimeCodes.Add(w);

        void Keep(AssignmentTimeCode old, AssignmentTimeCode keep)
        {
            old.Label = keep.Label;
            old.Description = keep.Description;
            old.IsDefault = keep.IsDefault;
            old.SortOrder = keep.SortOrder;
            wanted.Remove(keep);
        }
    }

    /// <summary>Tidkoder per uppdrag, standardkoden först.</summary>
    public static async Task<Dictionary<int, List<TimeCodeDto>>> ByAssignmentAsync(AppDbContext db, CancellationToken ct = default)
    {
        var all = await db.TimeCodes.AsNoTracking().ToListAsync(ct);
        return all.GroupBy(c => c.AssignmentId).ToDictionary(g => g.Key, g => Dtos(g));
    }
}
