namespace ModHub.Web.Data.Entities;

public sealed class User
{
    public int Id { get; set; }
    public long GitHubId { get; set; }
    public required string Login { get; set; }
    public string? AvatarUrl { get; set; }
    public DateTimeOffset GitHubCreatedAt { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsBanned { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}
