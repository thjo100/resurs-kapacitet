using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Hittar aktiva konton som fortfarande har standard- eller demolösenord (t.ex. efter en installation med demodata).</summary>
public static class SecurityCheck
{
    private static readonly (string User, string Password)[] Defaults = [("admin", "admin"), ("planerare", "planerare")];

    public static async Task<List<string>> AccountsWithDefaultPasswordAsync(AppDbContext db, CancellationToken ct = default)
    {
        var names = Defaults.Select(d => d.User).ToList();
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive && names.Contains(u.UserName)).ToListAsync(ct);
        return users
            .Where(u => Defaults.Any(d => d.User == u.UserName && Passwords.Verify(u, d.Password)))
            .Select(u => u.UserName)
            .OrderBy(n => n)
            .ToList();
    }
}
