namespace ModHub.Web.Data.Entities;

public sealed class ModSnapshot
{
    public required string Id { get; set; }
    public required string Repo { get; set; }
    public required string Name { get; set; }
    public required string Author { get; set; }
    public string? Description { get; set; }
    public string? IconUrl { get; set; }
    public List<string> Tags { get; set; } = [];
    public long Downloads { get; set; }
    public string? LatestVersion { get; set; }
    public required string DatabaseModJson { get; set; }
    public bool IsHiddenInDatabase { get; set; }
    public bool IsRemoved { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
    public double RatingAverage { get; set; }
    public int RatingCount { get; set; }
    public int CommentCount { get; set; }
}
