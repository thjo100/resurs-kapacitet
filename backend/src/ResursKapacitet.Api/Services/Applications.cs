using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Gemensamma regler för applikationsregistret (formulär, import och JSON).</summary>
public static partial class ApplicationViews
{
    public const int NameMaxLength = 120;
    public const int DescriptionMaxLength = 2000;
    public const int UrlMaxLength = 500;
    public const int FieldNameMaxLength = 60;
    public const int OptionMaxLength = 100;
    public const int ValueMaxLength = 500;
    public const int ContactNameMaxLength = 120;
    public const int MaxContacts = 30;
    public const int MaxFields = 40;

    public static readonly StringComparer Swedish = StringComparer.Create(new CultureInfo("sv-SE"), true);

    public static readonly Dictionary<ContactKind, string> ContactKindNames = new()
    {
        [ContactKind.It] = "IT",
        [ContactKind.Verksamhet] = "Verksamheten",
    };

    public static readonly Dictionary<ApplicationFieldType, string> FieldTypeNames = new()
    {
        [ApplicationFieldType.Lista] = "Lista",
        [ApplicationFieldType.Text] = "Text",
        [ApplicationFieldType.Lank] = "Länk",
    };

    [GeneratedRegex(@"^https?://\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex HttpUrl();

    [GeneratedRegex(@"^(https?://\S+|mailto:\S+)$", RegexOptions.IgnoreCase)]
    private static partial Regex LinkUrl();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    public static bool IsHttpUrl(string? s) => s is not null && s.Length <= UrlMaxLength && HttpUrl().IsMatch(s);
    public static bool IsLink(string? s) => s is not null && s.Length <= UrlMaxLength && LinkUrl().IsMatch(s);
    public static bool IsEmail(string? s) => s is not null && s.Length <= 200 && EmailPattern().IsMatch(s);

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Uppdragen i den ordning de visas: pågående och planerade först, sedan efter prioritet.</summary>
    public static IEnumerable<Assignment> OrderedAssignments(Application a) =>
        a.Assignments.Select(x => x.Assignment).OfType<Assignment>()
            .OrderBy(x => x.Status == AssignmentStatus.Klar).ThenBy(x => x.Priority).ThenBy(x => x.Name);

    /// <summary>Namn ur en cell: separerade med semikolon eller radbrytning.</summary>
    public static List<string> SplitNames(string? cell) =>
        (cell ?? "").Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => Clean(n)!).Where(n => n is not null).DistinctBy(n => n.ToLowerInvariant()).ToList();

    public static string Names(IEnumerable<ApplicationContact> contacts, ContactKind kind) =>
        string.Join(", ", contacts.Where(c => c.Kind == kind).OrderBy(c => c.SortOrder).Select(c => c.Name));

    /// <summary>
    /// Ersätter kontaktpersonerna av ett slag. Från formuläret gäller roll och e-post som de skickas. Vid import
    /// (keepDetails) behålls roll och e-post för namn som finns kvar när filen saknar dem.
    /// </summary>
    public static void ReplaceContacts(AppDbContext db, Application app, ContactKind kind, List<ApplicationContact> wanted,
        bool keepDetails = false)
    {
        var old = app.Contacts.Where(c => c.Kind == kind).ToList();
        foreach (var c in old)
        {
            var keep = wanted.FirstOrDefault(w => string.Equals(w.Name, c.Name, StringComparison.OrdinalIgnoreCase));
            if (keep is null)
            {
                app.Contacts.Remove(c);
                db.ApplicationContacts.Remove(c);
                continue;
            }
            c.Name = keep.Name;
            c.Role = keepDetails ? keep.Role ?? c.Role : keep.Role;
            c.Email = keepDetails ? keep.Email ?? c.Email : keep.Email;
            c.SortOrder = keep.SortOrder;
            wanted.Remove(keep);
        }
        foreach (var w in wanted)
        {
            w.Kind = kind;
            app.Contacts.Add(w);
        }
    }

    /// <summary>
    /// Sätter ett fältvärde. Tomt värde tar bort det. I ett listfält läggs ett nytt värde till i listan.
    /// Returnerar ett fel om värdet inte går att använda.
    /// </summary>
    public static string? SetValue(AppDbContext db, Application app, ApplicationField field, string? raw, List<string>? addedOptions = null)
    {
        var value = Clean(raw);
        // Nya fält (från importen) har inget id ännu, så de jämförs på objektet.
        var existing = app.FieldValues.FirstOrDefault(v => v.Field == field || (field.Id != 0 && v.FieldId == field.Id));
        if (value is null)
        {
            if (existing is not null)
            {
                app.FieldValues.Remove(existing);
                db.ApplicationFieldValues.Remove(existing);
            }
            return null;
        }

        switch (field.Type)
        {
            case ApplicationFieldType.Lista:
                if (value.Length > OptionMaxLength) return $"{field.Name}: värdet får vara högst {OptionMaxLength} tecken.";
                var option = field.Options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
                if (option is null)
                {
                    option = new ApplicationFieldOption { Value = value, SortOrder = field.Options.Count + 1 };
                    field.Options.Add(option);
                    addedOptions?.Add($"{field.Name}: {value}");
                }
                value = option.Value;
                break;
            case ApplicationFieldType.Lank:
                if (!IsLink(value)) return $"{field.Name}: länken måste börja med https://, http:// eller mailto:.";
                break;
            default:
                if (value.Length > ValueMaxLength) return $"{field.Name}: värdet får vara högst {ValueMaxLength} tecken.";
                break;
        }

        if (existing is null) app.FieldValues.Add(new ApplicationFieldValue { Field = field, FieldId = field.Id, Value = value });
        else existing.Value = value;
        return null;
    }

    /// <summary>Applikationer per uppdrag (id:n), för planeringen och uppdragslistan.</summary>
    public static async Task<Dictionary<int, List<int>>> AppIdsByAssignmentAsync(AppDbContext db, CancellationToken ct = default) =>
        (await db.ApplicationAssignments.AsNoTracking().ToListAsync(ct))
            .GroupBy(x => x.AssignmentId).ToDictionary(g => g.Key, g => g.Select(x => x.ApplicationId).ToList());
}
