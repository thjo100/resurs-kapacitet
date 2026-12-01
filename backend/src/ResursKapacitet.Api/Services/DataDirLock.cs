namespace ResursKapacitet.Api.Services;

/// <summary>
/// Exklusivt lås på datakatalogen medan appen kör (en låst fil, <c>.lock</c>). Hindrar att två instanser – t.ex. en
/// gammal compose-container och den nya tjänsten – skriver i samma SQLite-databas, och att en återställning körs
/// medan appen är igång. Låset släpps automatiskt när processen avslutas.
/// </summary>
public sealed class DataDirLock : IDisposable
{
    private readonly FileStream stream;

    private DataDirLock(FileStream stream) => this.stream = stream;

    public static DataDirLock? TryAcquire(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        try
        {
            // FileShare.None ger ett exklusivt (advisory) lås, även mellan containrar som delar volym.
            return new DataDirLock(new FileStream(Path.Combine(dataDir, ".lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Dispose() => stream.Dispose();
}
