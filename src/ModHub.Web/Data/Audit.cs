using ModHub.Web.Data.Entities;

namespace ModHub.Web.Data;

public static class Audit
{
    public static void Add(ModHubDbContext db, TimeProvider time, int? userId, string action, string targetKind, string targetId, string? details = null)
    {
        db.AuditEntries.Add(new AuditEntry
        {
            UserId = userId,
            Action = action,
            TargetKind = targetKind,
            TargetId = targetId,
            Details = details,
            CreatedAt = time.GetUtcNow(),
        });
    }
}
