namespace ModHub.Web.Data.Entities;

public sealed class Rating
{
    public int Id { get; set; }
    public required string ModId { get; set; }
    public int UserId { get; set; }
    public int Stars { get; set; }
    public string? ModVersion { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
