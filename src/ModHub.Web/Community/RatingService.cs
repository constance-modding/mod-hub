using Microsoft.EntityFrameworkCore;
using ModHub.Web.Auth;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Meta;
using ModHub.Web.Permissions;

namespace ModHub.Web.Community;

public sealed record RatingSummary(double Average, int Count);

public interface IRatingService
{
    Task<RatingSummary> GetSummaryAsync(string modId, CancellationToken ct = default);

    Task<int?> GetOwnAsync(ActingUser? user, string modId, CancellationToken ct = default);

    Task<Result> SetAsync(ActingUser? user, string modId, int stars, CancellationToken ct = default);

    Task<Result> RemoveAsync(ActingUser? user, string modId, CancellationToken ct = default);
}

public sealed class RatingService(
    IDbContextFactory<ModHubDbContext> factory,
    IParticipationGuard guard,
    IModPermissionService permissions,
    IActionLimiter limiter,
    IMetaIndexService meta,
    TimeProvider time) : IRatingService
{
    public async Task<RatingSummary> GetSummaryAsync(string modId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var snapshot = await db.Snapshots.AsNoTracking()
            .Where(s => s.Id == modId)
            .Select(s => new RatingSummary(s.RatingAverage, s.RatingCount))
            .FirstOrDefaultAsync(ct);
        return snapshot ?? new RatingSummary(0, 0);
    }

    public async Task<int?> GetOwnAsync(ActingUser? user, string modId, CancellationToken ct = default)
    {
        if (user is null)
        {
            return null;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Ratings.AsNoTracking()
            .Where(r => r.ModId == modId && r.UserId == user.Id)
            .Select(r => (int?)r.Stars)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Result> SetAsync(ActingUser? user, string modId, int stars, CancellationToken ct = default)
    {
        if (stars is < 1 or > 5)
        {
            return Result.Fail(ServiceError.Invalid, "Stars must be between 1 and 5.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var allowed = await guard.RequireAsync(db, user, requireAccountAge: true, ct);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var snapshot = await db.Snapshots.FindAsync([modId], ct);
        if (snapshot is null || snapshot.IsRemoved)
        {
            return Result.Fail(ServiceError.NotFound, "Mod not found.");
        }

        if (await permissions.IsRepoCollaboratorAsync(user, modId, ct))
        {
            return Result.Fail(ServiceError.Forbidden, "You cannot rate your own mod.");
        }

        if (!limiter.TryAcquire(user!.Id, LimitBucket.Write))
        {
            return Result.Fail(ServiceError.RateLimited, "Too many actions, slow down.");
        }

        var now = time.GetUtcNow();
        var updated = await UpdateExistingAsync(db, modId, user.Id, stars, snapshot.LatestVersion, now, ct);
        if (updated == 0)
        {
            db.Ratings.Add(new Rating { ModId = modId, UserId = user.Id, Stars = stars, ModVersion = snapshot.LatestVersion, UpdatedAt = now });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                await UpdateExistingAsync(db, modId, user.Id, stars, snapshot.LatestVersion, now, ct);
            }
        }

        Audit.Add(db, time, user.Id, "rating.set", "Mod", modId, stars.ToString());
        await db.SaveChangesAsync(ct);
        await RecomputeAsync(db, modId, ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> RemoveAsync(ActingUser? user, string modId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var allowed = await guard.RequireAsync(db, user, requireAccountAge: false, ct);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var rating = await db.Ratings.FirstOrDefaultAsync(r => r.ModId == modId && r.UserId == user!.Id, ct);
        if (rating is null)
        {
            return Result.Ok();
        }

        db.Ratings.Remove(rating);
        Audit.Add(db, time, user!.Id, "rating.remove", "Mod", modId);
        await db.SaveChangesAsync(ct);
        await RecomputeAsync(db, modId, ct);
        meta.Invalidate();
        return Result.Ok();
    }

    private static Task<int> UpdateExistingAsync(ModHubDbContext db, string modId, int userId, int stars, string? version, DateTimeOffset now, CancellationToken ct) =>
        db.Ratings.Where(r => r.ModId == modId && r.UserId == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Stars, stars)
                .SetProperty(r => r.ModVersion, version)
                .SetProperty(r => r.UpdatedAt, now), ct);

    private static Task RecomputeAsync(ModHubDbContext db, string modId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE Snapshots SET
              RatingCount = (SELECT COUNT(*) FROM Ratings WHERE ModId = {modId}),
              RatingAverage = COALESCE((SELECT AVG(CAST(Stars AS REAL)) FROM Ratings WHERE ModId = {modId}), 0)
            WHERE Id = {modId}
            """, ct);
}
