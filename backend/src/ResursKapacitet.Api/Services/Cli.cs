using System.Globalization;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Kommandon för drift som körs med samma image som appen, t.ex. från deploy/rk:
/// <code>
///   dotnet ResursKapacitet.Api.dll --backup [typ] [etikett]   säkerhetskopia (går bra medan appen kör)
///   dotnet ResursKapacitet.Api.dll --verify &lt;fil&gt;            integritetskontroll + schemaversion
///   dotnet ResursKapacitet.Api.dll --restore &lt;fil&gt; [typ]     återställ (appen måste vara stoppad)
///   dotnet ResursKapacitet.Api.dll --list-backups             lista säkerhetskopior
/// </code>
/// Kommandona startar aldrig webbappen och kör aldrig migreringar.
/// </summary>
public static class Cli
{
    private static readonly string[] Commands = ["--backup", "--verify", "--restore", "--list-backups"];

    public static bool IsCommand(string[] args) => args.Length > 0 && Commands.Contains(args[0]);

    public static async Task<int> RunAsync(string[] args, IConfiguration? config = null, TextWriter? stdout = null, TextWriter? stderr = null)
    {
        config ??= new ConfigurationBuilder().AddEnvironmentVariables().Build();
        stdout ??= Console.Out;
        stderr ??= Console.Error;
        var paths = AppPaths.Resolve(config, Directory.GetCurrentDirectory());
        var backups = new BackupService(BackupOptions.From(config, paths.DataDir), paths.DatabasePath, TimeProvider.System);

        try
        {
            switch (args[0])
            {
                case "--backup":
                {
                    var type = args.ElementAtOrDefault(1) ?? BackupTypes.Manual;
                    var file = await backups.CreateAsync(type, args.ElementAtOrDefault(2));
                    await stdout.WriteLineAsync(file.Path);
                    return 0;
                }
                case "--verify":
                {
                    var path = Required(args, 1, "--verify <fil>");
                    if (!File.Exists(path)) path = Path.Combine(backups.Options.BackupDir, Path.GetFileName(path));
                    var check = await BackupService.VerifyAsync(path);
                    if (!check.Ok)
                    {
                        await stderr.WriteLineAsync($"FEL: {check.Message}");
                        return 1;
                    }
                    await stdout.WriteLineAsync($"OK {check.LastMigration}");
                    return 0;
                }
                case "--restore":
                {
                    var source = Required(args, 1, "--restore <fil> [typ för nuvarande databas]");
                    var replacedType = args.ElementAtOrDefault(2) ?? BackupTypes.Replaced;
                    using var dataLock = DataDirLock.TryAcquire(paths.DataDir);
                    if (dataLock is null)
                    {
                        await stderr.WriteLineAsync("FEL: Appen kör fortfarande mot den här datakatalogen. Stoppa den först (rk restore gör det åt dig).");
                        return 1;
                    }
                    var (check, saved) = await backups.RestoreAsync(source, replacedType);
                    await stdout.WriteLineAsync($"Återställd från {source} (schema {check.LastMigration}).");
                    if (saved is not null) await stdout.WriteLineAsync($"Tidigare databas sparad som {saved}");
                    return 0;
                }
                case "--list-backups":
                    foreach (var f in backups.List())
                        await stdout.WriteLineAsync(string.Join('\t', f.Name, f.Type,
                            f.Size.ToString(CultureInfo.InvariantCulture), f.Created.ToString("yyyy-MM-dd HH:mm:ss")));
                    return 0;
            }
        }
        catch (BackupException ex)
        {
            await stderr.WriteLineAsync($"FEL: {ex.Message}");
            return 1;
        }
        return 2;
    }

    private static string Required(string[] args, int index, string usage) =>
        args.ElementAtOrDefault(index) ?? throw new BackupException($"Användning: {usage}");
}
