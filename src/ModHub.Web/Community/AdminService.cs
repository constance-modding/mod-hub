using Microsoft.EntityFrameworkCore;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Meta;
using ModHub.Web.Permissions;
using ModHub.Web.Sync;

namespace ModHub.Web.Community;

public sealed record ReportView(
    int Id,
    ReportTargetKind TargetKind,
    string ModId,
    int? CommentId,
    string? CommentExcerpt,
    string Reason,
    string ReporterLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    int? CommentAuthorId = null,
    string? CommentAuthorLogin = null);

public sealed record AdminPageView(string ModId, string Name, string Author, bool IsHidden, bool IsHiddenInDatabase, bool IsRemoved);

public sealed record AuditView(int Id, string? UserLogin, string Action, string TargetKind, string TargetId, string? Details, DateTimeOffset CreatedAt);

public sealed record AdminUserView(int Id, string Login, bool IsAdmin, bool IsBanned, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt);

public interface IAdminService
{
    Task<Result<IReadOnlyList<ReportView>>> ListReportsAsync(ActingUser? admin, bool includeResolved, CancellationToken ct = default);

    Task<Result> ResolveReportAsync(ActingUser? admin, int reportId, CancellationToken ct = default);

    Task<Result> SetPageHiddenAsync(ActingUser? admin, string modId, bool hidden, CancellationToken ct = default);

    Task<Result> SetUserBannedAsync(ActingUser? admin, int userId, bool banned, CancellationToken ct = default);

    Task<Result<IReadOnlyList<AdminUserView>>> SearchUsersAsync(ActingUser? admin, string? query, CancellationToken ct = default);

    Task<Result<IReadOnlyList<AuditView>>> ListAuditAsync(ActingUser? admin, int take = 100, int skip = 0, CancellationToken ct = default);

    Task<Result<SyncResult>> TriggerSyncAsync(ActingUser? admin, CancellationToken ct = default);

    Task<Result<IReadOnlyList<AdminPageView>>> ListPagesAsync(ActingUser? admin, string? query, CancellationToken ct = default);

    SyncStatus? GetSyncStatus();
}

public sealed class AdminService(
    IDbContextFactory<ModHubDbContext> factory,
    IDatabaseSyncService sync,
    IMetaIndexService meta,
    IModPermissionService permissions,
    TimeProvider time) : IAdminService
{
    public async Task<Result<IReadOnlyList<ReportView>>> ListReportsAsync(ActingUser? admin, bool includeResolved, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return Result<IReadOnlyList<ReportView>>.From(failure);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.Reports.AsNoTracking();
        if (!includeResolved)
        {
            query = query.Where(r => r.ResolvedAt == null);
        }

        var reports = await query.OrderByDescending(r => r.CreatedAt).Take(500).ToListAsync(ct);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Login, ct);
        var commentIds = reports.Where(r => r.CommentId is not null).Select(r => r.CommentId!.Value).ToList();
        var comments = await db.Comments.AsNoTracking().Where(c => commentIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        IReadOnlyList<ReportView> views = reports.Select(r => new ReportView(
            r.Id, r.TargetKind, r.ModId, r.CommentId,
            r.CommentId is { } cid && comments.TryGetValue(cid, out var body) ? Excerpt(body.BodyMarkdown) : null,
            r.Reason, users.GetValueOrDefault(r.ReporterUserId, "unknown"), r.CreatedAt, r.ResolvedAt,
            r.CommentId is { } c2 && comments.TryGetValue(c2, out var found) ? found.UserId : null,
            r.CommentId is { } c3 && comments.TryGetValue(c3, out var found3) ? users.GetValueOrDefault(found3.UserId) : null)).ToList();
        return Result<IReadOnlyList<ReportView>>.Ok(views);
    }

    public async Task<Result> ResolveReportAsync(ActingUser? admin, int reportId, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return failure;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var report = await db.Reports.FindAsync([reportId], ct);
        if (report is null)
        {
            return Result.Fail(ServiceError.NotFound, "Report not found.");
        }

        if (report.ResolvedAt is null)
        {
            report.ResolvedAt = time.GetUtcNow();
            report.ResolvedByUserId = admin!.Id;
        }

        Audit.Add(db, time, admin!.Id, "report.resolve", "Report", reportId.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result> SetPageHiddenAsync(ActingUser? admin, string modId, bool hidden, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return failure;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Snapshots.AnyAsync(s => s.Id == modId, ct))
        {
            return Result.Fail(ServiceError.NotFound, "Mod not found.");
        }

        var page = await db.Pages.FirstOrDefaultAsync(p => p.ModId == modId, ct);
        if (page is null)
        {
            page = new ModPage { ModId = modId };
            db.Pages.Add(page);
        }

        page.IsHidden = hidden;
        page.UpdatedAt = time.GetUtcNow();
        page.UpdatedByUserId = admin!.Id;
        Audit.Add(db, time, admin.Id, hidden ? "page.hide" : "page.unhide", "Page", modId);
        await db.SaveChangesAsync(ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> SetUserBannedAsync(ActingUser? admin, int userId, bool banned, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return failure;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.Users.FindAsync([userId], ct);
        if (user is null)
        {
            return Result.Fail(ServiceError.NotFound, "User not found.");
        }

        if (user.IsAdmin)
        {
            return Result.Fail(ServiceError.Invalid, "Administrators cannot be banned.");
        }

        user.IsBanned = banned;
        Audit.Add(db, time, admin!.Id, banned ? "user.ban" : "user.unban", "User", userId.ToString(), user.Login);
        await db.SaveChangesAsync(ct);
        permissions.Invalidate(userId);
        return Result.Ok();
    }

    public async Task<Result<IReadOnlyList<AdminUserView>>> SearchUsersAsync(ActingUser? admin, string? query, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return Result<IReadOnlyList<AdminUserView>>.From(failure);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var q = query.Trim().ToLower();
            users = users.Where(u => u.Login.ToLower().Contains(q));
        }

        IReadOnlyList<AdminUserView> views = (await users.OrderBy(u => u.Login).Take(100).ToListAsync(ct))
            .Select(u => new AdminUserView(u.Id, u.Login, u.IsAdmin, u.IsBanned, u.CreatedAt, u.LastSeenAt)).ToList();
        return Result<IReadOnlyList<AdminUserView>>.Ok(views);
    }

    public async Task<Result<IReadOnlyList<AuditView>>> ListAuditAsync(ActingUser? admin, int take = 100, int skip = 0, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return Result<IReadOnlyList<AuditView>>.From(failure);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var entries = await db.AuditEntries.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, 500)).ToListAsync(ct);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Login, ct);
        IReadOnlyList<AuditView> views = entries.Select(a => new AuditView(
            a.Id, a.UserId is { } id ? users.GetValueOrDefault(id) : null, a.Action, a.TargetKind, a.TargetId, a.Details, a.CreatedAt)).ToList();
        return Result<IReadOnlyList<AuditView>>.Ok(views);
    }

    public async Task<Result<SyncResult>> TriggerSyncAsync(ActingUser? admin, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return Result<SyncResult>.From(failure);
        }

        var result = await sync.SyncAsync(force: true, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        Audit.Add(db, time, admin!.Id, "sync.trigger", "Sync", "database", result.Error);
        await db.SaveChangesAsync(ct);
        return Result<SyncResult>.Ok(result);
    }

    public async Task<Result<IReadOnlyList<AdminPageView>>> ListPagesAsync(ActingUser? admin, string? query, CancellationToken ct = default)
    {
        if (await CheckAsync(admin, ct) is { } failure)
        {
            return Result<IReadOnlyList<AdminPageView>>.From(failure);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var snapshots = await db.Snapshots.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        var hidden = (await db.Pages.AsNoTracking().Where(p => p.IsHidden).Select(p => p.ModId).ToListAsync(ct)).ToHashSet();
        IReadOnlyList<AdminPageView> views = snapshots
            .Where(s => string.IsNullOrWhiteSpace(query)
                || s.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || s.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(s => new AdminPageView(s.Id, s.Name, s.Author, hidden.Contains(s.Id), s.IsHiddenInDatabase, s.IsRemoved))
            .ToList();
        return Result<IReadOnlyList<AdminPageView>>.Ok(views);
    }

    public SyncStatus? GetSyncStatus() => sync.LastStatus;

    private async Task<Result?> CheckAsync(ActingUser? admin, CancellationToken ct)
    {
        if (admin is null)
        {
            return Result.Fail(ServiceError.Unauthenticated, "Login required.");
        }

        if (!admin.IsAdmin)
        {
            return Result.Fail(ServiceError.Forbidden, "Administrator access required.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var stored = await db.Users.AsNoTracking().Where(u => u.Id == admin.Id).Select(u => new { u.IsAdmin, u.IsBanned }).FirstOrDefaultAsync(ct);
        if (stored is null)
        {
            return Result.Fail(ServiceError.Unauthenticated, "Unknown user.");
        }

        if (stored.IsBanned)
        {
            return Result.Fail(ServiceError.Banned, "This account is banned.");
        }

        return stored.IsAdmin ? null : Result.Fail(ServiceError.Forbidden, "Administrator access required.");
    }

    private static string Excerpt(string body) => body.Length <= 140 ? body : body[..140] + "...";
}