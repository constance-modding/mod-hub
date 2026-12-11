namespace ModHub.Web.Options;

public sealed class GitHubOptions
{
    public const string SectionName = "GitHub";

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}
