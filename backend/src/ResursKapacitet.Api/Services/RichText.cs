using System.Net;
using System.Text;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Sanerar "Om mig" (HTML från redigeraren eller inklistrat från Word/Teams) till en liten tillåten mängd:
/// stycke, rubrik, fet, kursiv, listor, citat, radbrytning och länkar (http, https, mailto).
///
/// Utdata byggs om från grunden: bara taggar som skrivs här, all text kodas om och länkar kontrolleras.
/// Därför blir resultatet säkert även om indata är trasig eller försöker lura en parser.
/// </summary>
public static class RichText
{
    public const int MaxLength = 20000;
    private const int MaxInput = 200_000;
    private const int MaxDepth = 24;

    // Taggar som behålls (efter att ha översatts med Map). Övriga tas bort men innehållet behålls.
    private static readonly HashSet<string> Allowed = ["p", "h3", "ul", "ol", "li", "blockquote", "b", "i", "a"];

    private static readonly Dictionary<string, string> Map = new()
    {
        ["strong"] = "b", ["em"] = "i", ["div"] = "p",
        ["h1"] = "h3", ["h2"] = "h3", ["h4"] = "h3", ["h5"] = "h3", ["h6"] = "h3",
    };

    // Taggar vars innehåll aldrig ska visas.
    private static readonly HashSet<string> DropWithContent =
        ["script", "style", "template", "iframe", "object", "embed", "noscript", "textarea", "title", "head", "svg", "math", "select", "xml"];

    private static readonly HashSet<string> Blocks = ["p", "h3", "ul", "ol", "li", "blockquote", "br"];

    public class TooLongException(string message) : Exception(message);

    /// <summary>Adressen till en bild som laddats upp i en info från funktionschefen (v1.38).</summary>
    public const string NoteImagePrefix = "/api/info/images/";

    /// <summary>Sanerad HTML, eller null om det inte finns någon text kvar.</summary>
    /// <param name="allowImages">
    /// Behåll bilder (v1.38), men bara de som laddats upp i appen (NoteImagePrefix + id). Andra bilder tas bort.
    /// En text med bara bilder räknas som innehåll.
    /// </param>
    public static string? Sanitize(string? html, bool allowImages = false)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        if (html.Length > MaxInput) throw new TooLongException("Texten är för lång.");

        var sb = new StringBuilder();
        var stack = new List<string>();
        var hasText = false;

        foreach (var tok in Tokenize(html))
        {
            switch (tok.Kind)
            {
                case TokKind.Text:
                    var text = WebUtility.HtmlDecode(tok.Value);
                    if (text.Trim().Length > 0) hasText = true;
                    sb.Append(WebUtility.HtmlEncode(text));
                    break;

                case TokKind.Start:
                {
                    var name = Map.GetValueOrDefault(tok.Value, tok.Value);
                    if (name == "br")
                    {
                        sb.Append("<br>");
                        break;
                    }
                    if (name == "img")
                    {
                        if (allowImages && NoteImageId(tok.Src) is { } imageId)
                        {
                            sb.Append("<img src=\"").Append(NoteImagePrefix).Append(imageId).Append("\" alt=\"")
                                .Append(WebUtility.HtmlEncode(Shorten(WebUtility.HtmlDecode(tok.Alt ?? ""), 200))).Append("\">");
                            hasText = true;
                        }
                        break;
                    }
                    if (!Allowed.Contains(name) || stack.Count >= MaxDepth) break;
                    if (name == "a")
                    {
                        if (SafeHref(tok.Href) is not { } href)
                        {
                            stack.Add("#a"); // länk utan giltig adress: behåll texten, hoppa över sluttaggen
                            break;
                        }
                        sb.Append("<a href=\"").Append(WebUtility.HtmlEncode(href))
                            .Append("\" target=\"_blank\" rel=\"noopener noreferrer\">");
                    }
                    else sb.Append('<').Append(name).Append('>');
                    stack.Add(name);
                    break;
                }

                case TokKind.End:
                {
                    var name = Map.GetValueOrDefault(tok.Value, tok.Value);
                    var i = name == "a" ? stack.FindLastIndex(s => s is "a" or "#a") : stack.LastIndexOf(name);
                    if (i < 0) break;
                    // Stäng allt som ligger ovanpå (felaktig nästling i indata).
                    for (var k = stack.Count - 1; k >= i; k--)
                        if (stack[k] != "#a") sb.Append("</").Append(stack[k]).Append('>');
                    stack.RemoveRange(i, stack.Count - i);
                    break;
                }
            }
        }

        for (var k = stack.Count - 1; k >= 0; k--)
            if (stack[k] != "#a") sb.Append("</").Append(stack[k]).Append('>');

        if (!hasText) return null;
        var result = sb.ToString().Trim();
        if (result.Length > MaxLength)
            throw new TooLongException($"Texten är för lång (högst {MaxLength} tecken med formatering).");
        return result;
    }

    /// <summary>Texten utan formatering (för sökning och sammanfattningar).</summary>
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var sb = new StringBuilder();
        foreach (var tok in Tokenize(html))
        {
            if (tok.Kind == TokKind.Text) sb.Append(WebUtility.HtmlDecode(tok.Value));
            else if (Blocks.Contains(Map.GetValueOrDefault(tok.Value, tok.Value))) sb.Append(' ');
        }
        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Id:t på de uppladdade bilderna i en text (v1.38).</summary>
    public static List<int> NoteImageIds(string? html)
    {
        var ids = new List<int>();
        if (string.IsNullOrEmpty(html)) return ids;
        foreach (var tok in Tokenize(html))
            if (tok.Kind == TokKind.Start && tok.Value == "img" && NoteImageId(tok.Src) is { } id) ids.Add(id);
        return ids;
    }

    private static int? NoteImageId(string? src)
    {
        if (src is null) return null;
        var v = WebUtility.HtmlDecode(src).Trim();
        // Redigeraren kan ge en fullständig adress (https://server/api/info/images/3): bara sökvägen räknas.
        if (Uri.TryCreate(v, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https") v = abs.AbsolutePath;
        if (!v.StartsWith(NoteImagePrefix, StringComparison.Ordinal)) return null;
        var rest = v[NoteImagePrefix.Length..];
        return rest.Length is > 0 and <= 9 && rest.All(char.IsAsciiDigit) ? int.Parse(rest) : null;
    }

    private static string Shorten(string s, int max) => s.Length > max ? s[..max] : s;

    private static string? SafeHref(string? raw)
    {
        if (raw is null) return null;
        var href = WebUtility.HtmlDecode(raw).Trim();
        if (href.Length is 0 or > 500 || href.Any(char.IsControl)) return null;
        if (!Uri.TryCreate(href, UriKind.Absolute, out var uri)) return null;
        return uri.Scheme is "http" or "https" or "mailto" ? href : null;
    }

    private enum TokKind { Text, Start, End }

    private readonly record struct Token(TokKind Kind, string Value, string? Href = null, string? Src = null, string? Alt = null);

    /// <summary>Enkel, tolerant uppdelning i text, starttaggar och sluttaggar. Kommentarer och &lt;!…&gt; hoppas över.</summary>
    private static IEnumerable<Token> Tokenize(string s)
    {
        var i = 0;
        while (i < s.Length)
        {
            var lt = s.IndexOf('<', i);
            if (lt < 0)
            {
                yield return new Token(TokKind.Text, s[i..]);
                yield break;
            }
            if (lt > i) yield return new Token(TokKind.Text, s[i..lt]);

            if (string.CompareOrdinal(s, lt, "<!--", 0, 4) == 0)
            {
                var endC = s.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                i = endC < 0 ? s.Length : endC + 3;
                continue;
            }

            var p = lt + 1;
            var isEnd = p < s.Length && s[p] == '/';
            if (isEnd) p++;

            if (p < s.Length && (s[p] == '!' || s[p] == '?'))
            {
                var gt0 = s.IndexOf('>', p);
                i = gt0 < 0 ? s.Length : gt0 + 1;
                continue;
            }

            if (p >= s.Length || !char.IsAsciiLetter(s[p]))
            {
                // Ett ensamt "<" är vanlig text.
                yield return new Token(TokKind.Text, "<");
                i = lt + 1;
                continue;
            }

            var nameStart = p;
            while (p < s.Length && (char.IsAsciiLetterOrDigit(s[p]) || s[p] == ':' || s[p] == '-')) p++;
            var name = s[nameStart..p].ToLowerInvariant();

            // Läs attribut fram till ">" (citattecken respekteras).
            string? href = null, src = null, alt = null;
            var closed = false;
            while (p < s.Length)
            {
                var c = s[p];
                if (c == '>') { closed = true; p++; break; }
                if (char.IsWhiteSpace(c) || c == '/') { p++; continue; }
                var an = p;
                while (p < s.Length && !char.IsWhiteSpace(s[p]) && s[p] != '=' && s[p] != '>' && s[p] != '/') p++;
                var attr = s[an..p].ToLowerInvariant();
                while (p < s.Length && char.IsWhiteSpace(s[p])) p++;
                string? value = null;
                if (p < s.Length && s[p] == '=')
                {
                    p++;
                    while (p < s.Length && char.IsWhiteSpace(s[p])) p++;
                    if (p < s.Length && (s[p] == '"' || s[p] == '\''))
                    {
                        var q = s[p];
                        var close = s.IndexOf(q, p + 1);
                        if (close < 0) { p = s.Length; break; }
                        value = s[(p + 1)..close];
                        p = close + 1;
                    }
                    else
                    {
                        var vs = p;
                        while (p < s.Length && !char.IsWhiteSpace(s[p]) && s[p] != '>') p++;
                        value = s[vs..p];
                    }
                }
                if (attr == "href") href = value;
                else if (attr == "src") src = value;
                else if (attr == "alt") alt = value;
                if (an == p) p++; // skydd mot oändlig loop
            }
            if (!closed)
            {
                // Ofullständig tagg i slutet: hoppa över den.
                yield break;
            }
            i = p;

            if (!isEnd && DropWithContent.Contains(name))
            {
                var endTag = s.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
                if (endTag < 0) yield break;
                var gt = s.IndexOf('>', endTag);
                i = gt < 0 ? s.Length : gt + 1;
                continue;
            }

            yield return new Token(isEnd ? TokKind.End : TokKind.Start, name, href, src, alt);
        }
    }
}
