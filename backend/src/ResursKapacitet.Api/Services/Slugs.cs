using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Adresser (slugs) till team-, person- och applikationssidor, t.ex. /team/plattform, /person/kalle-anka och
/// /applikationer/arendehantering.
/// Bara a–z, 0–9 och bindestreck. Byts en adress sparas den gamla som alias så att gamla länkar fungerar.
/// </summary>
public static partial class Slugs
{
    public const int MaxLength = 60;
    public const string TeamKind = "team";
    public const string PersonKind = "person";
    public const string AppKind = "app";

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidPattern();

    public static bool IsValid(string? slug) =>
        !string.IsNullOrEmpty(slug) && slug.Length <= MaxLength && ValidPattern().IsMatch(slug);

    /// <summary>"Kalle Änka" → "kalle-anka". Tomt resultat om namnet saknar bokstäver och siffror.</summary>
    public static string Slugify(string? text)
    {
        var s = (text ?? "").Trim().ToLowerInvariant()
            .Replace("å", "a").Replace("ä", "a").Replace("ö", "o")
            .Replace("æ", "ae").Replace("ø", "o").Replace("ß", "ss");
        var sb = new StringBuilder(s.Length);
        var dash = false;
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (dash && sb.Length > 0) sb.Append('-');
                sb.Append(c);
                dash = false;
            }
            else dash = true;
        }
        var slug = sb.ToString();
        return slug.Length <= MaxLength ? slug : slug[..MaxLength].TrimEnd('-');
    }

    /// <summary>Första lediga varianten av base: base, base-2, base-3 …</summary>
    public static string Unique(string baseSlug, ISet<string> taken, string fallback)
    {
        var b = string.IsNullOrEmpty(baseSlug) ? fallback : baseSlug;
        if (!taken.Contains(b)) return b;
        for (var i = 2; ; i++)
        {
            var suffix = $"-{i}";
            var candidate = (b.Length + suffix.Length > MaxLength ? b[..(MaxLength - suffix.Length)].TrimEnd('-') : b) + suffix;
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    /// <summary>Ger alla team, resurser och applikationer i ChangeTracker som saknar adress en ledig adress utifrån namnet.</summary>
    public static async Task AssignMissingAsync(AppDbContext db, CancellationToken ct)
    {
        var apps = db.ChangeTracker.Entries<Application>()
            .Where(e => e.State != EntityState.Deleted && e.State != EntityState.Detached && string.IsNullOrEmpty(e.Entity.Slug))
            .Select(e => e.Entity).ToList();
        if (apps.Count > 0)
        {
            var taken = await TakenAsync(db, AppKind, ct);
            foreach (var a in apps)
            {
                a.Slug = Unique(Slugify(a.Name), taken, "applikation");
                taken.Add(a.Slug);
            }
        }

        var teams = db.ChangeTracker.Entries<Team>()
            .Where(e => e.State != EntityState.Deleted && e.State != EntityState.Detached && string.IsNullOrEmpty(e.Entity.Slug))
            .Select(e => e.Entity).ToList();
        var resources = db.ChangeTracker.Entries<Resource>()
            .Where(e => e.State != EntityState.Deleted && e.State != EntityState.Detached && string.IsNullOrEmpty(e.Entity.Slug))
            .Select(e => e.Entity).ToList();

        if (teams.Count > 0)
        {
            var taken = await TakenAsync(db, TeamKind, ct);
            foreach (var t in teams)
            {
                t.Slug = Unique(Slugify(t.Name), taken, "team");
                taken.Add(t.Slug);
            }
        }

        if (resources.Count > 0)
        {
            var taken = await TakenAsync(db, PersonKind, ct);
            foreach (var r in resources)
            {
                r.Slug = Unique(Slugify(r.Name), taken, "person");
                taken.Add(r.Slug);
            }
        }
    }

    /// <summary>Adresser som är upptagna: nuvarande (i databasen och osparade) och gamla (alias).</summary>
    public static async Task<HashSet<string>> TakenAsync(AppDbContext db, string kind, CancellationToken ct = default)
    {
        var current = kind switch
        {
            TeamKind => await db.Teams.AsNoTracking().Where(t => t.Slug != null).Select(t => t.Slug!).ToListAsync(ct),
            AppKind => await db.Applications.AsNoTracking().Where(a => a.Slug != null).Select(a => a.Slug!).ToListAsync(ct),
            _ => await db.Resources.AsNoTracking().Where(r => r.Slug != null).Select(r => r.Slug!).ToListAsync(ct),
        };
        var tracked = kind switch
        {
            TeamKind => db.ChangeTracker.Entries<Team>().Select(e => e.Entity.Slug),
            AppKind => db.ChangeTracker.Entries<Application>().Select(e => e.Entity.Slug),
            _ => db.ChangeTracker.Entries<Resource>().Select(e => e.Entity.Slug),
        };
        var aliases = await db.SlugAliases.AsNoTracking().Where(a => a.Kind == kind).Select(a => a.Slug).ToListAsync(ct);
        return current.Concat(tracked.OfType<string>()).Concat(aliases).ToHashSet();
    }

    /// <summary>Kontrollerar att en ny adress är giltig och inte används av något annat team/någon annan person.</summary>
    public static async Task<string?> ValidateAsync(AppDbContext db, string kind, int id, string slug)
    {
        if (!IsValid(slug))
            return $"Adressen får bara innehålla a–z, 0–9 och bindestreck (högst {MaxLength} tecken), t.ex. plattform eller team-1.";
        var used = kind switch
        {
            TeamKind => await db.Teams.AnyAsync(t => t.Slug == slug && t.Id != id),
            AppKind => await db.Applications.AnyAsync(a => a.Slug == slug && a.Id != id),
            _ => await db.Resources.AnyAsync(r => r.Slug == slug && r.Id != id),
        };
        return used ? $"Adressen {slug} används redan." : null;
    }

    /// <summary>
    /// Byter adress och sparar den gamla som alias (gamla länkar fortsätter fungera).
    /// Ett alias som pekade på något annat och som nu tas i anspråk tas bort.
    /// </summary>
    public static async Task ChangeAsync(AppDbContext db, string kind, int id, string? oldSlug, string newSlug)
    {
        if (oldSlug == newSlug) return;
        var claimed = await db.SlugAliases.Where(a => a.Kind == kind && a.Slug == newSlug).ToListAsync();
        db.SlugAliases.RemoveRange(claimed);
        if (!string.IsNullOrEmpty(oldSlug) &&
            !await db.SlugAliases.AnyAsync(a => a.Kind == kind && a.Slug == oldSlug))
            db.SlugAliases.Add(new SlugAlias { Kind = kind, Slug = oldSlug, TargetId = id });
    }

    /// <summary>
    /// När ett team eller en person byter namn följer adressen med, om den fortfarande är den automatiska
    /// (samma som det gamla namnet). En egen vald adress ändras inte. Returnerar den nya adressen eller null.
    /// </summary>
    public static async Task<string?> FollowRenameAsync(AppDbContext db, string kind, int id, string? currentSlug,
        string oldName, string newName)
    {
        if (string.IsNullOrEmpty(currentSlug) || oldName == newName) return null;
        var auto = Slugify(oldName);
        var isAuto = currentSlug == auto ||
                     (currentSlug.StartsWith(auto + "-") && int.TryParse(currentSlug[(auto.Length + 1)..], out _));
        if (!isAuto) return null;
        var wanted = Slugify(newName);
        if (string.IsNullOrEmpty(wanted) || wanted == auto) return null;
        var taken = await TakenAsync(db, kind);
        taken.Remove(currentSlug);
        var next = Unique(wanted, taken, kind);
        await ChangeAsync(db, kind, id, currentSlug, next);
        return next;
    }

    /// <summary>Id för adressen: nuvarande adress, gammal adress (alias) eller id som tal.</summary>
    public static async Task<int?> ResolveAsync(AppDbContext db, string kind, string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        var id = kind switch
        {
            TeamKind => await db.Teams.Where(t => t.Slug == slug).Select(t => (int?)t.Id).FirstOrDefaultAsync(),
            AppKind => await db.Applications.Where(a => a.Slug == slug).Select(a => (int?)a.Id).FirstOrDefaultAsync(),
            _ => await db.Resources.Where(r => r.Slug == slug).Select(r => (int?)r.Id).FirstOrDefaultAsync(),
        };
        if (id is not null) return id;
        var alias = await db.SlugAliases.AsNoTracking().FirstOrDefaultAsync(a => a.Kind == kind && a.Slug == slug);
        if (alias is not null) return alias.TargetId;
        return int.TryParse(slug, out var n) ? n : null;
    }

    /// <summary>Tar bort gamla adresser som pekar på ett borttaget team/en borttagen person.</summary>
    public static async Task RemoveAliasesAsync(AppDbContext db, string kind, int id) =>
        db.SlugAliases.RemoveRange(await db.SlugAliases.Where(a => a.Kind == kind && a.TargetId == id).ToListAsync());

    /// <summary>Ger befintliga team och resurser en adress (körs vid start efter uppgradering).</summary>
    public static async Task BackfillAsync(AppDbContext db)
    {
        var teams = await db.Teams.Where(t => t.Slug == null || t.Slug == "").OrderBy(t => t.SortOrder).ThenBy(t => t.Id).ToListAsync();
        var resources = await db.Resources.Where(r => r.Slug == null || r.Slug == "").OrderBy(r => r.SortOrder).ThenBy(r => r.Id).ToListAsync();
        if (teams.Count + resources.Count > 0) await db.SaveChangesAsync();
    }
}
