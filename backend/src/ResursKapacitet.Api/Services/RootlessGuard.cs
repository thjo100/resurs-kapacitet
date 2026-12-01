namespace ResursKapacitet.Api.Services;

/// <summary>
/// Skydd för image-varianten "rootless". Den kör appen som root i containern, vilket är säkert i rootless Podman
/// (root i containern är då den vanliga användaren på värden), men inte under riktig root (Podman som root eller
/// Docker utan user namespace). Då vägrar appen starta och hänvisar till standardvarianten.
/// </summary>
public static class RootlessGuard
{
    /// <summary>Returnerar ett felmeddelande om appen inte får starta, annars null.</summary>
    public static string? Check(Func<string, string?> env, Func<string, string?> readFile)
    {
        if (!string.Equals(env("RK_VARIANT"), "rootless", StringComparison.OrdinalIgnoreCase)) return null;
        if (string.Equals(env("ALLOW_REAL_ROOT"), "true", StringComparison.OrdinalIgnoreCase)) return null;
        if (!IsRealRoot(readFile("/proc/self/status"), readFile("/proc/self/uid_map"))) return null;

        return "Image-varianten 'rootless' körs här som riktig root (Podman som root eller Docker). " +
               "Använd standardvarianten (taggar utan -rootless) i stället, eller kör den här varianten med rootless Podman. " +
               "Sätt ALLOW_REAL_ROOT=true om du verkligen vill fortsätta.";
    }

    /// <summary>
    /// Sant om processen har uid 0 och uid 0 i containern är uid 0 på värden (ingen user namespace).
    /// </summary>
    public static bool IsRealRoot(string? procStatus, string? uidMap)
    {
        if (procStatus is null || uidMap is null) return false;

        var uidLine = procStatus.Split('\n').FirstOrDefault(l => l.StartsWith("Uid:", StringComparison.Ordinal));
        var effectiveUid = uidLine?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(2);
        if (effectiveUid != "0") return false;

        // uid_map: "<uid i containern> <uid på värden> <antal>". Identitetsmappning = ingen user namespace.
        foreach (var line in uidMap.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0] == "0") return parts[1] == "0";
        }
        return false;
    }

    public static string? TryRead(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch { return null; }
    }
}
