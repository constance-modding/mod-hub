using Microsoft.EntityFrameworkCore;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.GitHub;

namespace ModHub.Web.Auth;

public interface IUserStore
{
    Task<User> UpsertAsync(GitHubUserInfo info, bool isAdmin, CancellationToken ct = default);

    Task<User?> GetAsync(int userId, CancellationToken ct = default);
}

public sealed class UserStore(IDbContextFactory<ModHubDbContext> factory, TimeProvider time) : IUserStore
{
    public async Task<User> UpsertAsync(GitHubUserInfo info, bool isAdmin, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = time.GetUtcNow();
        var user = await db.Users.FirstOrDefaultAsync(u => u.GitHubId == info.Id, ct);
        if (user is null)
        {
            user = new User
            {
                GitHubId = info.Id,
                Login = info.Login,
                CreatedAt = now,
            };
            db.Users.Add(user);
        }

        user.Login = info.Login;
        user.AvatarUrl = info.AvatarUrl;
        user.GitHubCreatedAt = info.CreatedAt;
        user.IsAdmin = isAdmin;
        user.LastSeenAt = now;
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task<User?> GetAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
    }
}
