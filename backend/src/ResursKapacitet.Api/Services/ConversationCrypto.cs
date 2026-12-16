using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Kryptering av medarbetarsamtalen (lager 5): AES-256-GCM. Nyckeln läses som fil från /run/secrets/samtal-nyckel
/// (32 slumpade byte som base64, se README) eller inställningen Samtal:Nyckel. Den hamnar aldrig i Git, loggen eller
/// säkerhetskopian av datakatalogen. Utan nyckel går samtalen inte att använda, men säkerhetslarmen fungerar.
///
/// Samma nyckel ger också kontrollsummorna i hashkedjorna (HMAC-SHA256), så att den som bara har databasen inte kan
/// räkna om kedjan efter att ha ändrat en rad.
/// </summary>
public sealed class ConversationCrypto
{
    public const string Prefix = "enc1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;
    private readonly byte[] _hmacKey;

    private ConversationCrypto(byte[] key)
    {
        _key = key;
        // En egen nyckel för kontrollsummorna, härledd ur samtalsnyckeln.
        _hmacKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, info: "resurs-kapacitet hashkedja"u8.ToArray());
    }

    /// <summary>Nyckeln som appen använder, eller null om den saknas. Sätts vid start.</summary>
    public static ConversationCrypto? Current { get; private set; }

    /// <summary>Läser nyckeln från inställningarna. Returnerar ett felmeddelande om nyckeln finns men är fel.</summary>
    public static string? Configure(IConfiguration config)
    {
        var raw = config["Samtal:Nyckel"] ?? config["samtal-nyckel"];
        if (string.IsNullOrWhiteSpace(raw))
        {
            Current = null;
            return null;
        }
        try
        {
            var key = Convert.FromBase64String(raw.Trim());
            if (key.Length != 32) return "Krypteringsnyckeln för medarbetarsamtal måste vara 32 byte som base64 (openssl rand -base64 32).";
            Current = new ConversationCrypto(key);
            return null;
        }
        catch (FormatException)
        {
            return "Krypteringsnyckeln för medarbetarsamtal är inte giltig base64 (openssl rand -base64 32).";
        }
    }

    /// <summary>För testerna.</summary>
    public static ConversationCrypto FromKey(byte[] key) => new(key);

    public static bool Available => Current is not null;

    public string Encrypt(string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(_key, TagSize)) aes.Encrypt(nonce, data, cipher, tag);
        var all = new byte[NonceSize + TagSize + cipher.Length];
        nonce.CopyTo(all, 0);
        tag.CopyTo(all, NonceSize);
        cipher.CopyTo(all, NonceSize + TagSize);
        return Prefix + Convert.ToBase64String(all);
    }

    public string Decrypt(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return stored;
        var all = Convert.FromBase64String(stored[Prefix.Length..]);
        if (all.Length < NonceSize + TagSize) throw new CryptographicException("För kort chiffertext.");
        var plain = new byte[all.Length - NonceSize - TagSize];
        using (var aes = new AesGcm(_key, TagSize))
            aes.Decrypt(all.AsSpan(0, NonceSize), all.AsSpan(NonceSize + TagSize), all.AsSpan(NonceSize, TagSize), plain);
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>HMAC-SHA256 som hex, för hashkedjorna.</summary>
    public string Mac(string data) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes(data)));

    /// <summary>
    /// EF-värdeomvandlaren för krypterade fält. Utan nyckel går det inte att spara eller läsa samtal, och
    /// endpoints svarar 503 innan något läses (se ConversationEndpoints).
    /// </summary>
    public sealed class Converter() : ValueConverter<string?, string?>(
        v => v == null ? null : Require().Encrypt(v),
        v => v == null ? null : Require().Decrypt(v));

    private static ConversationCrypto Require() =>
        Current ?? throw new InvalidOperationException("Krypteringsnyckeln för medarbetarsamtal saknas.");
}
