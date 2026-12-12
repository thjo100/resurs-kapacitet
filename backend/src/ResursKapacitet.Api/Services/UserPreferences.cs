using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Personliga visningsval (sortering, gruppering, kolumner, visningsläge) som sparas på kontot, så att
/// de följer med mellan datorer och webbläsare. Lagras som ett JSON-objekt: nyckel → värde.
/// Webbläsaren bestämmer vilka nycklar som finns, servern kontrollerar bara form och storlek.
/// </summary>
public static partial class UserPreferences
{
    public const int MaxLength = 8000;
    public const int MaxKeys = 50;

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,59}$")]
    private static partial Regex KeyPattern();

    public static bool IsValidKey(string key) => KeyPattern().IsMatch(key);

    /// <summary>Läser de sparade valen. Saknas de eller är de trasiga blir det en tom samling.</summary>
    public static Dictionary<string, JsonElement> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Lägger ändringarna ovanpå de sparade valen. Värdet null tar bort valet. Nycklar som inte skickas
    /// lämnas orörda, så två flikar som ändrar olika val skriver inte över varandra.
    /// </summary>
    public static (Dictionary<string, JsonElement>? Result, string? Error) Merge(string? current,
        IReadOnlyDictionary<string, JsonElement>? changes)
    {
        if (changes is null) return (null, "Skicka valen som ett objekt.");
        var result = Parse(current);
        foreach (var (key, value) in changes)
        {
            if (!IsValidKey(key)) return (null, $"Ogiltigt namn på visningsval: {Shorten(key)}");
            if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) result.Remove(key);
            else result[key] = value.Clone();
        }
        if (result.Count > MaxKeys) return (null, $"Högst {MaxKeys} visningsval kan sparas.");
        if (Serialize(result).Length > MaxLength) return (null, "Visningsvalen är för stora för att sparas.");
        return (result, null);
    }

    public static string? Serialize(Dictionary<string, JsonElement> prefs) =>
        prefs.Count == 0 ? null : JsonSerializer.Serialize(prefs);

    private static string Shorten(string s) => s.Length > 40 ? s[..40] + "…" : s;
}
