using Microsoft.EntityFrameworkCore;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;

namespace ModHub.Web.Community;

public sealed record MyComment(int Id, string ModId, string ModName, string BodyMarkdown, DateTimeOffset CreatedAt, CommentState State);

public sealed record MyRating(string ModId, string ModName, int Stars, DateTimeOffset UpdatedAt);

public sealed record MyActivity(IReadOnlyList<MyComment> Comments, IReadOnlyList<MyRating> Ratings);

public interface IActivityService
{
    Task<MyActivity> GetAsync(ActingUser user, CancellationToken ct = default);
}

public sealed class ActivityService(IDbContextFactory<ModHubDbContext> factory) : IActivityService
{
    public async Task<MyActivity> GetAsync(ActingUser user, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var names = await db.Snapshots.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var comments = await db.Comments.AsNoTracking()
            .Where(c => c.UserId == user.Id && c.State != CommentState.Deleted)
            .ToListAsync(ct);
        var ratings = await db.Ratings.AsNoTracking().Where(r => r.UserId == user.Id).ToListAsync(ct);
        return new MyActivity(
            comments.OrderByDescending(c => c.CreatedAt)
                .Select(c => new MyComment(c.Id, c.ModId, names.GetValueOrDefault(c.ModId, c.ModId), c.BodyMarkdown, c.CreatedAt, c.State))
                .ToList(),
            ratings.OrderByDescending(r => r.UpdatedAt)
                .Select(r => new MyRating(r.ModId, names.GetValueOrDefault(r.ModId, r.ModId), r.Stars, r.UpdatedAt))
                .ToList());
    }
}
