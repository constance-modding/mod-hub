namespace ModHub.Web.Data.Entities;

public sealed class ModPage
{
    public required string ModId { get; set; }
    public string? Summary { get; set; }
    public string? DescriptionMarkdown { get; set; }
    public string? Website { get; set; }
    public string? Discord { get; set; }
    public string? Wiki { get; set; }
    public string? Issues { get; set; }
    public string? Nexus { get; set; }
    public int? BannerImageId { get; set; }
    public bool IsHidden { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public int? UpdatedByUserId { get; set; }
}
