using Microsoft.EntityFrameworkCore;
using ModHub.Web.Auth;
using ModHub.Web.Common;
using ModHub.Web.Content;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;

namespace ModHub.Web.Community;

public interface IReportService
{
    Task<Result> ReportPageAsync(ActingUser? user, string modId, string reason, CancellationToken ct = default);

    Task<Result> ReportCommentAsync(ActingUser? user, int commentId, string reason, CancellationToken ct = default);
}

public sealed class ReportService(
    IDbContextFactory<ModHubDbContext> factory,
    IParticipationGuard guard,
    IActionLimiter limiter,
    TimeProvider time) : IReportService
{
    public const int MaxReason = 500;

    public async Task<Result> ReportPageAsync(ActingUser? user, string modId, string reason, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await IsPublicPageAsync(db, modId, ct))
        {
            return Result.Fail(ServiceError.NotFound, "Mod not found.");
        }

        return await CreateAsync(db, user, ReportTargetKind.Page, modId, null, reason, ct);
    }

    public async Task<Result> ReportCommentAsync(ActingUser? user, int commentId, string reason, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var comment = await db.Comments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == commentId, ct);
        if (comment is null || comment.State != CommentState.Visible || !await IsPublicPageAsync(db, comment.ModId, ct))
        {
            return Result.Fail(ServiceError.NotFound, "Comment not found.");
        }

        return await CreateAsync(db, user, ReportTargetKind.Comment, comment.ModId, commentId, reason, ct);
    }

    private static async Task<bool> IsPublicPageAsync(ModHubDbContext db, string modId, CancellationToken ct)
    {
        var snapshot = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == modId, ct);
        if (snapshot is null)
        {
            return false;
        }

        var page = await db.Pages.AsNoTracking().FirstOrDefaultAsync(p => p.ModId == modId, ct);
        return Visibility.IsPublic(snapshot, page);
    }

    private async Task<Result> CreateAsync(ModHubDbContext db, ActingUser? user, ReportTargetKind kind, string modId, int? commentId, string reason, CancellationToken ct)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxReason)
        {
            return Result.Fail(ServiceError.Invalid, $"The reason must be between 1 and {MaxReason} characters.");
        }

        var allowed = await guard.RequireAsync(db, user, requireAccountAge: false, ct);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var duplicate = await db.Reports.AnyAsync(r =>
            r.ReporterUserId == user!.Id && r.TargetKind == kind && r.ModId == modId && r.CommentId == commentId && r.ResolvedAt == null, ct);
        if (duplicate)
        {
            return Result.Fail(ServiceError.Conflict, "You already have an open report on this target.");
        }

        if (!limiter.TryAcquire(user!.Id, LimitBucket.Write))
        {
            return Result.Fail(ServiceError.RateLimited, "Too many actions, slow down.");
        }

        db.Reports.Add(new Report
        {
            TargetKind = kind,
            ModId = modId,
            CommentId = commentId,
            Reason = trimmed,
            ReporterUserId = user.Id,
            CreatedAt = time.GetUtcNow(),
        });
        Audit.Add(db, time, user.Id, "report.create", kind.ToString(), commentId?.ToString() ?? modId, trimmed);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }
}
