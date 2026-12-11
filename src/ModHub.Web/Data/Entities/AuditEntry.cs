namespace ModHub.Web.Data.Entities;

public sealed class AuditEntry
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public required string Action { get; set; }
    public required string TargetKind { get; set; }
    public required string TargetId { get; set; }
    public string? Details { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
