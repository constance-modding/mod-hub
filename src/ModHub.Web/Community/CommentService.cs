using Microsoft.EntityFrameworkCore;
using ModHub.Web.Auth;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.GitHub;
using ModHub.Web.Markdown;
using ModHub.Web.Meta;
using ModHub.Web.Permissions;

namespace ModHub.Web.Community;

public sealed record CommentView(
    int Id,
    int? ParentId,
    int UserId,
    string Login,
    string? AvatarUrl,
    string? BodyMarkdown,
    string? BodyHtml,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    CommentState State,
    bool IsPinned,
    IReadOnlyList<CommentView> Replies,
    bool IsModAuthor = false);

public interface ICommentService
{
    Task<IReadOnlyList<CommentView>> ListAsync(string modId, ActingUser? viewer, CancellationToken ct = default);

    Task<Result<CommentView>> CreateAsync(ActingUser? user, string modId, string body, int? parentId = null, CancellationToken ct = default);

    Task<Result> EditAsync(ActingUser? user, int commentId, string body, CancellationToken ct = default);

    Task<Result> DeleteOwnAsync(ActingUser? user, int commentId, CancellationToken ct = default);

    Task<Result> SetHiddenAsync(ActingUser? user, int commentId, bool hidden, CancellationToken ct = default);

    Task<Result> SetPinnedAsync(ActingUser? user, int commentId, bool pinned, CancellationToken ct = default);
}

public sealed class CommentService(
    IDbContextFactory<ModHubDbContext> factory,
    IParticipationGuard guard,
    IModPermissionService permissions,
    IActionLimiter limiter,
    IMarkdownRenderer markdown,
    IMetaIndexService meta,
    TimeProvider time) : ICommentService
{
    public const int MaxBody = 2000;

    public async Task<IReadOnlyList<CommentView>> ListAsync(string modId, ActingUser? viewer, CancellationToken ct = default)
    {
        var canModerate = false;
        if (viewer is not null)
        {
            try
            {
                canModerate = await permissions.CanEditAsync(viewer, modId, ct);
            }
            catch (GitHubUnavailableException)
            {
            }
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.Comments.AsNoTracking().Where(c => c.ModId == modId).ToListAsync(ct);
        var userIds = rows.Select(r => r.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ct);

        var authors = await ModAuthorIdsAsync(db, modId, users.Values, ct);
        var repliesByParent = rows.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
        var result = new List<CommentView>();
        foreach (var top in rows.Where(c => c.ParentId is null)
                     .OrderByDescending(c => c.IsPinned).ThenByDescending(c => c.CreatedAt))
        {
            var replies = repliesByParent[top.Id]
                .Where(r => IsShown(r, viewer, canModerate, hasVisibleReplies: false))
                .OrderBy(r => r.CreatedAt)
                .Select(r => ToView(r, users, viewer, canModerate, [], authors))
                .ToList();
            var hasVisibleReplies = replies.Count > 0;
            if (IsShown(top, viewer, canModerate, hasVisibleReplies))
            {
                result.Add(ToView(top, users, viewer, canModerate, replies, authors));
            }
        }

        return result;
    }

    public async Task<Result<CommentView>> CreateAsync(ActingUser? user, string modId, string body, int? parentId = null, CancellationToken ct = default)
    {
        var trimmed = body?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxBody)
        {
            return Result<CommentView>.Fail(ServiceError.Invalid, $"Comments must be between 1 and {MaxBody} characters.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var allowed = await guard.RequireAsync(db, user, requireAccountAge: true, ct);
        if (!allowed.IsSuccess)
        {
            return Result<CommentView>.From(allowed);
        }

        if (!await db.Snapshots.AnyAsync(s => s.Id == modId && !s.IsRemoved, ct))
        {
            return Result<CommentView>.Fail(ServiceError.NotFound, "Mod not found.");
        }

        if (parentId is { } pid)
        {
            var parent = await db.Comments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == pid, ct);
            if (parent is null || parent.ModId != modId || parent.State == CommentState.Deleted)
            {
                return Result<CommentView>.Fail(ServiceError.NotFound, "Parent comment not found.");
            }

            if (parent.ParentId is not null)
            {
                return Result<CommentView>.Fail(ServiceError.Invalid, "Replies can only be one level deep.");
            }
        }

        if (!limiter.TryAcquire(user!.Id, LimitBucket.Write))
        {
            return Result<CommentView>.Fail(ServiceError.RateLimited, "Too many actions, slow down.");
        }

        var comment = new Comment
        {
            ModId = modId,
            UserId = user.Id,
            ParentId = parentId,
            BodyMarkdown = trimmed,
            CreatedAt = time.GetUtcNow(),
            State = CommentState.Visible,
        };
        db.Comments.Add(comment);
        await db.SaveChangesAsync(ct);
        Audit.Add(db, time, user.Id, "comment.create", "Comment", comment.Id.ToString());
        await RecountAsync(db, modId, ct);
        meta.Invalidate();
        return Result<CommentView>.Ok(ToView(comment, new Dictionary<int, User> { [allowed.Value!.Id] = allowed.Value }, user, false, [], await ModAuthorIdsAsync(db, modId, [allowed.Value], ct)));
    }

    public async Task<Result> EditAsync(ActingUser? user, int commentId, string body, CancellationToken ct = default)
    {
        var trimmed = body?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxBody)
        {
            return Result.Fail(ServiceError.Invalid, $"Comments must be between 1 and {MaxBody} characters.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var allowed = await guard.RequireAsync(db, user, requireAccountAge: false, ct);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var comment = await db.Comments.FindAsync([commentId], ct);
        if (comment is null || comment.State == CommentState.Deleted)
        {
            return Result.Fail(ServiceError.NotFound, "Comment not found.");
        }

        if (comment.UserId != user!.Id || comment.State != CommentState.Visible)
        {
            return Result.Fail(ServiceError.Forbidden, "You can only edit your own visible comments.");
        }

        if (!limiter.TryAcquire(user.Id, LimitBucket.Write))
        {
            return Result.Fail(ServiceError.RateLimited, "Too many actions, slow down.");
        }

        comment.BodyMarkdown = trimmed;
        comment.EditedAt = time.GetUtcNow();
        Audit.Add(db, time, user.Id, "comment.edit", "Comment", commentId.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result> DeleteOwnAsync(ActingUser? user, int commentId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var allowed = await guard.RequireAsync(db, user, requireAccountAge: false, ct);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var comment = await db.Comments.FindAsync([commentId], ct);
        if (comment is null || comment.State == CommentState.Deleted)
        {
            return Result.Fail(ServiceError.NotFound, "Comment not found.");
        }

        if (comment.UserId != user!.Id)
        {
            return Result.Fail(ServiceError.Forbidden, "You can only delete your own comments.");
        }

        comment.State = CommentState.Deleted;
        comment.IsPinned = false;
        Audit.Add(db, time, user.Id, "comment.delete", "Comment", commentId.ToString());
        await db.SaveChangesAsync(ct);
        await RecountAsync(db, comment.ModId, ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> SetHiddenAsync(ActingUser? user, int commentId, bool hidden, CancellationToken ct = default)
    {
        var (comment, db, failure) = await LoadForModerationAsync(user, commentId, ct);
        await using var _ = db;
        if (failure is not null)
        {
            return failure;
        }

        if (comment!.State == CommentState.Deleted)
        {
            return Result.Fail(ServiceError.Invalid, "The comment is deleted.");
        }

        if (comment.State == CommentState.HiddenByAdmin && !user!.IsAdmin)
        {
            return Result.Fail(ServiceError.Forbidden, "Only administrators can change a comment hidden by an administrator.");
        }

        comment.State = hidden
            ? (user!.IsAdmin ? CommentState.HiddenByAdmin : CommentState.HiddenByModAuthor)
            : CommentState.Visible;
        if (hidden)
        {
            comment.IsPinned = false;
        }

        Audit.Add(db!, time, user!.Id, hidden ? "comment.hide" : "comment.unhide", "Comment", commentId.ToString());
        await db!.SaveChangesAsync(ct);
        await RecountAsync(db, comment.ModId, ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> SetPinnedAsync(ActingUser? user, int commentId, bool pinned, CancellationToken ct = default)
    {
        var (comment, db, failure) = await LoadForModerationAsync(user, commentId, ct);
        await using var _ = db;
        if (failure is not null)
        {
            return failure;
        }

        if (comment!.ParentId is not null || comment.State != CommentState.Visible)
        {
            return Result.Fail(ServiceError.Invalid, "Only visible top-level comments can be pinned.");
        }

        comment.IsPinned = pinned;
        Audit.Add(db!, time, user!.Id, pinned ? "comment.pin" : "comment.unpin", "Comment", commentId.ToString());
        await db!.SaveChangesAsync(ct);
        return Result.Ok();
    }

    private async Task<(Comment? Comment, ModHubDbContext? Db, Result? Failure)> LoadForModerationAsync(ActingUser? user, int commentId, CancellationToken ct)
    {
        var db = await factory.CreateDbContextAsync(ct);
        var allowed = await guard.RequireAsync(db, user, requireAccountAge: false, ct);
        if (!allowed.IsSuccess)
        {
            return (null, db, allowed);
        }

        var comment = await db.Comments.FindAsync([commentId], ct);
        if (comment is null)
        {
            return (null, db, Result.Fail(ServiceError.NotFound, "Comment not found."));
        }

        if (!await permissions.CanEditAsync(user, comment.ModId, ct))
        {
            return (null, db, Result.Fail(ServiceError.Forbidden, "Only the mod authors and admins can moderate comments."));
        }

        return (comment, db, null);
    }

    private static Task RecountAsync(ModHubDbContext db, string modId, CancellationToken ct) =>
        db.Snapshots.Where(s => s.Id == modId)
            .ExecuteUpdateAsync(s => s.SetProperty(
                x => x.CommentCount,
                x => db.Comments.Count(c => c.ModId == modId && c.State == CommentState.Visible)), ct);

    private static bool IsShown(Comment comment, ActingUser? viewer, bool canModerate, bool hasVisibleReplies)
    {
        if (comment.State == CommentState.Visible || canModerate)
        {
            return true;
        }

        if (viewer is not null && comment.UserId == viewer.Id && comment.State != CommentState.Deleted)
        {
            return true;
        }

        return hasVisibleReplies;
    }

    private CommentView ToView(Comment c, IReadOnlyDictionary<int, User> users, ActingUser? viewer, bool canModerate, IReadOnlyList<CommentView> replies, ISet<int>? authors = null)
    {
        users.TryGetValue(c.UserId, out var author);
        var showBody = c.State == CommentState.Visible
            || (canModerate && c.State != CommentState.Deleted)
            || (viewer is not null && viewer.Id == c.UserId && c.State != CommentState.Deleted);
        return new CommentView(
            c.Id, c.ParentId, c.UserId, author?.Login ?? "unknown", author?.AvatarUrl,
            showBody ? c.BodyMarkdown : null,
            showBody ? markdown.Render(c.BodyMarkdown) : null,
            c.CreatedAt, c.EditedAt, c.State, c.IsPinned, replies, authors?.Contains(c.UserId) == true);
    }

    private static async Task<HashSet<int>> ModAuthorIdsAsync(ModHubDbContext db, string modId, IEnumerable<User> commenters, CancellationToken ct)
    {
        var ids = new HashSet<int>();
        var snapshot = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == modId, ct);
        var owner = snapshot?.Repo.Split('/', StringSplitOptions.RemoveEmptyEntries)[0];
        if (owner is not null)
        {
            foreach (var user in commenters.Where(u => string.Equals(u.Login, owner, StringComparison.OrdinalIgnoreCase)))
            {
                ids.Add(user.Id);
            }
        }

        var editors = await db.AuditEntries.AsNoTracking()
            .Where(a => a.TargetKind == "Page" && a.TargetId == modId && a.UserId != null
                && (a.Action == "page.update" || a.Action.StartsWith("image.") || a.Action.StartsWith("banner.")))
            .Select(a => a.UserId!.Value)
            .Distinct()
            .ToListAsync(ct);
        ids.UnionWith(editors);

        var lastEditor = await db.Pages.AsNoTracking().Where(p => p.ModId == modId).Select(p => p.UpdatedByUserId).FirstOrDefaultAsync(ct);
        if (lastEditor is not null)
        {
            ids.Add(lastEditor.Value);
        }

        return ids;
    }
}
