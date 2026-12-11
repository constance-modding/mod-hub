using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.GitHub;

namespace ModHub.Web.Permissions;

public sealed record EditableMod(string ModId, string Name, string Repo, string? IconUrl);

public interface IModPermissionService
{
    Task<bool> CanEditAsync(ActingUser? user, string modId, CancellationToken ct = default);

    Task<bool> IsRepoCollaboratorAsync(ActingUser? user, string modId, CancellationToken ct = default);

    Task<IReadOnlyList<EditableMod>> EditableModsAsync(ActingUser user, CancellationToken ct = default);

    void Invalidate(int userId);
}

public sealed class ModPermissionService(
    IDbContextFactory<ModHubDbContext> factory,
    IGitHubApi gitHub,
    IMemoryCache cache,
    ILogger<ModPermissionService>? logger = null) : IModPermissionService
{
    private static readonly TimeSpan RepoTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ListTtl = TimeSpan.FromMinutes(10);

    public Task<bool> CanEditAsync(ActingUser? user, string modId, CancellationToken ct = default) =>
        CheckAsync(user, modId, adminOverride: true, ct);

    public Task<bool> IsRepoCollaboratorAsync(ActingUser? user, string modId, CancellationToken ct = default) =>
        CheckAsync(user, modId, adminOverride: false, ct);

    private async Task<bool> CheckAsync(ActingUser? user, string modId, bool adminOverride, CancellationToken ct)
    {
        if (user is null)
        {
            return false;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var dbUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == user.Id, ct);
        if (dbUser is null || dbUser.IsBanned)
        {
            return false;
        }

        var snapshot = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == modId, ct);
        if (snapshot is null)
        {
            return false;
        }

        if (adminOverride && (user.IsAdmin || dbUser.IsAdmin))
        {
            return true;
        }

        if (string.IsNullOrEmpty(user.Token))
        {
            return false;
        }

        var key = $"perm:{user.Id}:{snapshot.Repo.ToLowerInvariant()}";
        if (cache.TryGetValue(key, out bool cached))
        {
            return cached;
        }

        try
        {
            var repo = await gitHub.GetRepoAsync(user.Token, snapshot.Repo, ct);
            var allowed = repo is { CanPush: true };
            cache.Set(key, allowed, RepoTtl);
            return allowed;
        }
        catch (GitHubUnavailableException ex)
        {
            logger?.LogWarning(ex, "GitHub permission check unavailable for {Repo}; denying without caching.", snapshot.Repo);
            return false;
        }
    }

    public async Task<IReadOnlyList<EditableMod>> EditableModsAsync(ActingUser user, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var dbUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == user.Id, ct);
        if (dbUser is null || dbUser.IsBanned)
        {
            return [];
        }

        var snapshots = await db.Snapshots.AsNoTracking().Where(s => !s.IsRemoved).OrderBy(s => s.Name).ToListAsync(ct);
        if (user.IsAdmin || dbUser.IsAdmin)
        {
            return snapshots.Select(ToEditable).ToList();
        }

        if (string.IsNullOrEmpty(user.Token))
        {
            return [];
        }

        var key = $"editable:{user.Id}";
        if (!cache.TryGetValue(key, out HashSet<string>? repos) || repos is null)
        {
            try
            {
                var list = await gitHub.ListUserReposAsync(user.Token, ct);
                repos = list.Where(r => r.CanPush).Select(r => r.FullName.ToLowerInvariant()).ToHashSet();
                cache.Set(key, repos, ListTtl);
            }
            catch (GitHubUnavailableException ex)
            {
                logger?.LogWarning(ex, "GitHub repo listing unavailable; returning no editable mods without caching.");
                return [];
            }
        }

        return snapshots.Where(s => repos.Contains(s.Repo.ToLowerInvariant())).Select(ToEditable).ToList();
    }

    public void Invalidate(int userId)
    {
        cache.Remove($"editable:{userId}");
    }

    private static EditableMod ToEditable(Data.Entities.ModSnapshot s) => new(s.Id, s.Name, s.Repo, s.IconUrl);
}
