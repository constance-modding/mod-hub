namespace ModHub.Web.Data.Entities;

public enum CommentState
{
    Visible,
    HiddenByModAuthor,
    HiddenByAdmin,
    Deleted,
}

public sealed class Comment
{
    public int Id { get; set; }
    public required string ModId { get; set; }
    public int UserId { get; set; }
    public int? ParentId { get; set; }
    public required string BodyMarkdown { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
    public CommentState State { get; set; }
    public bool IsPinned { get; set; }
}
