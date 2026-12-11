namespace ModHub.Web.Data.Entities;

public enum ReportTargetKind
{
    Page,
    Comment,
}

public sealed class Report
{
    public int Id { get; set; }
    public ReportTargetKind TargetKind { get; set; }
    public required string ModId { get; set; }
    public int? CommentId { get; set; }
    public required string Reason { get; set; }
    public int ReporterUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public int? ResolvedByUserId { get; set; }
}
