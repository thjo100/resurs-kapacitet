using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Förslag från användarna (v1.11): gränser och namn som visas.</summary>
public static class FeedbackRules
{
    public const int TitleMaxLength = 120;
    public const int DescriptionMaxLength = 4000;
    public const int ReplyMaxLength = 2000;
    public const int PageMaxLength = 200;
    public const int NameMaxLength = 120;

    public static readonly Dictionary<FeedbackKind, string> KindNames = new()
    {
        [FeedbackKind.Funktion] = "Ny funktion",
        [FeedbackKind.Forbattring] = "Förbättring",
        [FeedbackKind.Fel] = "Fel",
    };

    public static readonly Dictionary<FeedbackStatus, string> StatusNames = new()
    {
        [FeedbackStatus.Ny] = "Ny",
        [FeedbackStatus.Planerad] = "Planerad",
        [FeedbackStatus.Pagaende] = "Pågår",
        [FeedbackStatus.Klar] = "Klar",
        [FeedbackStatus.Avvisad] = "Avvisad",
    };

    /// <summary>Förslag som inte är klara eller avvisade.</summary>
    public static bool IsOpen(FeedbackStatus s) => s is FeedbackStatus.Ny or FeedbackStatus.Planerad or FeedbackStatus.Pagaende;

    /// <summary>Text med radbrytningar: trimmas, tom blir null.</summary>
    public static string? CleanText(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Replace("\r\n", "\n").Trim();

    /// <summary>En rad: blanksteg slås ihop, tom blir null.</summary>
    public static string? CleanLine(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Sidan där förslaget lämnades. Bara adresser i appen (/…), annars ingen.</summary>
    public static string? CleanPage(string? s)
    {
        var p = CleanLine(s);
        if (p is null || !p.StartsWith('/') || p.StartsWith("//")) return null;
        return p.Length > PageMaxLength ? p[..PageMaxLength] : p;
    }
}
