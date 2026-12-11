namespace ModHub.Web.GitHub;

public sealed record GitHubUserInfo(long Id, string Login, string? AvatarUrl, DateTimeOffset CreatedAt);

public sealed record GitHubRepoInfo(string FullName, bool Push, bool Admin)
{
    public bool CanPush => Push || Admin;
}
