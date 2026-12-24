using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResursKapacitet.Api.Services;

/// <summary>En egen ruta på teamsidan (v1.40): rubrik och enkel text där radbrytningar behålls och adresser blir länkar.</summary>
public record TeamBoxDto(string Id, string Title, string Text);

/// <summary>Teamsidans upplägg (v1.40): rutorna i huvudspalten och sidospalten, i ordning, och teamets egna rutor.</summary>
public record TeamLayoutDto(List<string> Main, List<string> Side, List<TeamBoxDto> Boxes);

/// <summary>
/// Teamsidans upplägg som teamledaren (eller planerare och admin) bestämmer för alla som öppnar sidan.
/// Sparas som JSON i Team.PageLayout. Rutor som har tillkommit sedan upplägget sparades hamnar sist i sin spalt.
/// </summary>
public static partial class TeamLayout
{
    public static readonly string[] DefaultMain = ["om-oss", "medlemmar", "uppdrag", "applikationer", "teknik"];
    public static readonly string[] DefaultSide = ["kompetenser", "onskemal", "lankar", "bestall", "kontakt"];
    public const int MaxBoxes = 8;
    public const int TitleMaxLength = 80;
    public const int TextMaxLength = 4000;

    [GeneratedRegex("^egen-[0-9]{1,4}$")]
    private static partial Regex BoxId();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static TeamLayoutDto Default => new([.. DefaultMain], [.. DefaultSide], []);

    /// <summary>Läser det sparade upplägget. Saknas det eller är det trasigt gäller standard.</summary>
    public static TeamLayoutDto Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return Default;
        try
        {
            var l = JsonSerializer.Deserialize<TeamLayoutDto>(stored, Json);
            return l is null ? Default : Normalize(l);
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    /// <summary>
    /// Okända rutor och dubbletter tas bort. Fasta rutor som saknas läggs sist i sin standardspalt, och egna rutor
    /// som inte står i någon spalt hamnar sist i huvudspalten.
    /// </summary>
    public static TeamLayoutDto Normalize(TeamLayoutDto l)
    {
        var boxes = (l.Boxes ?? []).Where(b => b is not null && BoxId().IsMatch(b.Id ?? ""))
            .GroupBy(b => b.Id).Select(g => g.First()).ToList();
        var known = DefaultMain.Concat(DefaultSide).Concat(boxes.Select(b => b.Id)).ToHashSet();
        var seen = new HashSet<string>();
        List<string> Clean(IEnumerable<string>? ids) => (ids ?? []).Where(id => id is not null && known.Contains(id) && seen.Add(id)).ToList();
        var main = Clean(l.Main);
        var side = Clean(l.Side);
        main.AddRange(DefaultMain.Where(seen.Add));
        side.AddRange(DefaultSide.Where(seen.Add));
        main.AddRange(boxes.Select(b => b.Id).Where(seen.Add));
        return new TeamLayoutDto(main, side, boxes);
    }

    /// <summary>Kontrollerar ett upplägg från webbläsaren. Ger felet som text, eller null om det går att spara.</summary>
    public static string? Validate(TeamLayoutDto l)
    {
        var boxes = l.Boxes ?? [];
        if (boxes.Count > MaxBoxes) return $"Högst {MaxBoxes} egna rutor.";
        foreach (var b in boxes)
        {
            if (b is null || !BoxId().IsMatch(b.Id ?? "")) return "Ogiltig egen ruta.";
            var title = (b.Title ?? "").Trim();
            if (title.Length == 0) return "Varje egen ruta behöver en rubrik.";
            if (title.Length > TitleMaxLength) return $"Rubriken får vara högst {TitleMaxLength} tecken.";
            if ((b.Text ?? "").Trim().Length > TextMaxLength) return $"Texten i {title} får vara högst 4 000 tecken.";
        }
        if (boxes.Select(b => b.Id).Distinct().Count() != boxes.Count) return "Två egna rutor har samma id.";
        return null;
    }

    /// <summary>Sparas som JSON, eller null när upplägget är standard (så att nya rutor och ändrad standard når teamet).</summary>
    public static string? Serialize(TeamLayoutDto l)
    {
        var n = Normalize(l with
        {
            Boxes = (l.Boxes ?? []).Select(b => b with { Title = b.Title.Trim(), Text = (b.Text ?? "").Trim().Replace("\r\n", "\n") }).ToList(),
        });
        var isDefault = n.Boxes.Count == 0 && n.Main.SequenceEqual(DefaultMain) && n.Side.SequenceEqual(DefaultSide);
        return isDefault ? null : JsonSerializer.Serialize(n, Json);
    }
}
