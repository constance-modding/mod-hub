namespace ModHub.Web.GitHub;

public interface IGitHubApi
{
    Task<GitHubUserInfo?> GetUserAsync(string token, CancellationToken ct = default);

    Task<GitHubRepoInfo?> GetRepoAsync(string token, string ownerRepo, CancellationToken ct = default);

    Task<IReadOnlyList<GitHubRepoInfo>> ListUserReposAsync(string token, CancellationToken ct = default);
}
