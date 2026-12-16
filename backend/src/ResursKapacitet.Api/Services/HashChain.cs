using System.Security.Cryptography;
using System.Text;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Hashkedjor för loggar som bara får växa: åtkomstloggen och ändringshistoriken i samtalen (lager 4 och 4b) och
/// säkerhetslarmen. Varje rads kontrollsumma bygger på raden före, så en ändrad eller borttagen rad bryter kedjan.
/// Med samtalsnyckeln blir summan en HMAC ("h1:"), som inte går att räkna om utan nyckeln. Utan nyckel en vanlig
/// SHA-256 ("s1:"), som ändå visar ändringar som görs utan att kedjan räknas om.
/// </summary>
public static class HashChain
{
    public const string Genesis = "start";

    public static string Compute(string prevHash, params object?[] fields)
    {
        var data = prevHash + "\u001f" + string.Join("\u001f", fields.Select(Format));
        if (ConversationCrypto.Current is { } c) return "h1:" + c.Mac(data);
        return "s1:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    }

    /// <summary>Stämmer raden med sin föregångare och sitt innehåll? En summa gjord med en annan metod räknas om med den.</summary>
    public static bool Matches(string hash, string prevHash, params object?[] fields)
    {
        var data = prevHash + "\u001f" + string.Join("\u001f", fields.Select(Format));
        if (hash.StartsWith("h1:", StringComparison.Ordinal))
            return ConversationCrypto.Current is { } c && CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(hash), Encoding.ASCII.GetBytes("h1:" + c.Mac(data)));
        if (hash.StartsWith("s1:", StringComparison.Ordinal))
            return hash == "s1:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
        return false;
    }

    private static string Format(object? v) => v switch
    {
        null => "",
        DateTime d => d.ToUniversalTime().ToString("O"),
        DateOnly d => d.ToString("yyyy-MM-dd"),
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>
    /// Går igenom en kedja i ordning. Returnerar index för första raden som inte stämmer, eller null om allt stämmer.
    /// </summary>
    public static int? FirstBreak<T>(IReadOnlyList<T> rows, Func<T, string> prev, Func<T, string> hash, Func<T, object?[]> fields)
    {
        var expectedPrev = Genesis;
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (prev(r) != expectedPrev || !Matches(hash(r), prev(r), fields(r))) return i;
            expectedPrev = hash(r);
        }
        return null;
    }
}
