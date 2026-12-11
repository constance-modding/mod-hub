using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModHub.Web.Data;
using ModHub.Web.GitHub;
using ModHub.Web.Options;

namespace ModHub.Web.Auth;

public interface IAdminPolicy
{
    Task<bool> ResolveAtLoginAsync(GitHubUserInfo info, CancellationToken ct = default);

    bool IsAdmin(long githubId, string login, bool storedAdmin);

    Task ReconcileAsync(CancellationToken ct = default);
}

public sealed class AdminPolicy(
    IDbContextFactory<ModHubDbContext> factory,
    IOptions<SiteOptions> options,
    ILogger<AdminPolicy>? logger = null) : IAdminPolicy
{
    public async Task<bool> ResolveAtLoginAsync(GitHubUserInfo info, CancellationToken ct = default)
    {
        var site = options.Value;
        if (site.IsAdminId(info.Id))
        {
            return true;
        }

        if (!site.IsAdminLogin(info.Login))
        {
            return false;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var login = info.Login.ToLower();
        var claimedByOther = await db.Users.AnyAsync(u => u.IsAdmin && u.GitHubId != info.Id && u.Login.ToLower() == login, ct);
        if (claimedByOther)
        {
            logger?.LogWarning("Login {Login} is configured in Site:Admins but already resolved to another GitHub id; not granting admin.", info.Login);
            return false;
        }

        logger?.LogWarning("Admin {Login} resolved from Site:Admins; add {Id} to Site:AdminIds and remove the login.", info.Login, info.Id);
        return true;
    }

    public bool IsAdmin(long githubId, string login, bool storedAdmin) =>
        options.Value.IsAdminId(githubId) || (storedAdmin && options.Value.IsAdminLogin(login));

    public async Task ReconcileAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var admins = await db.Users.Where(u => u.IsAdmin).ToListAsync(ct);
        var changed = false;
        foreach (var user in admins.Where(u => !IsAdmin(u.GitHubId, u.Login, u.IsAdmin)))
        {
            user.IsAdmin = false;
            changed = true;
            logger?.LogWarning("User {Login} is no longer configured as admin; admin flag cleared.", user.Login);
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct);
        }
    }
}
