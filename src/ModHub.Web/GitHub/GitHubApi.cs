using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ModHub.Web.GitHub;

public sealed class GitHubApi(HttpClient http) : IGitHubApi
{
    private const int PerPage = 100;
    private const int MaxPages = 10;

    public async Task<GitHubUserInfo?> GetUserAsync(string token, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("user", token, ct);
        if (doc is null)
        {
            return null;
        }

        var root = doc.RootElement;
        return new GitHubUserInfo(
            root.GetProperty("id").GetInt64(),
            root.GetProperty("login").GetString() ?? string.Empty,
            root.TryGetProperty("avatar_url", out var avatar) ? avatar.GetString() : null,
            root.GetProperty("created_at").GetDateTimeOffset());
    }

    public async Task<GitHubRepoInfo?> GetRepoAsync(string token, string ownerRepo, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"repos/{ownerRepo}", token, ct);
        return doc is null ? null : ParseRepo(doc.RootElement);
    }

    public async Task<IReadOnlyList<GitHubRepoInfo>> ListUserReposAsync(string token, CancellationToken ct = default)
    {
        var repos = new List<GitHubRepoInfo>();
        for (var page = 1; page <= MaxPages; page++)
        {
            var path = $"user/repos?affiliation=owner,collaborator,organization_member&per_page={PerPage}&page={page}";
            using var doc = await GetJsonAsync(path, token, ct);
            if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            var count = 0;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                count++;
                repos.Add(ParseRepo(item));
            }

            if (count < PerPage)
            {
                break;
            }
        }

        return repos;
    }

    private static GitHubRepoInfo ParseRepo(JsonElement element)
    {
        var push = false;
        var admin = false;
        if (element.TryGetProperty("permissions", out var permissions) && permissions.ValueKind == JsonValueKind.Object)
        {
            push = permissions.TryGetProperty("push", out var p) && p.ValueKind == JsonValueKind.True;
            admin = permissions.TryGetProperty("admin", out var a) && a.ValueKind == JsonValueKind.True;
        }

        return new GitHubRepoInfo(element.GetProperty("full_name").GetString() ?? string.Empty, push, admin);
    }

    private static bool IsRateLimited(HttpResponseMessage response) =>
        response.Headers.RetryAfter is not null
        || (response.Headers.TryGetValues("x-ratelimit-remaining", out var values) && values.FirstOrDefault() == "0");

    private async Task<JsonDocument?> GetJsonAsync(string path, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new GitHubUnavailableException("GitHub request failed.", ex);
        }

        using var _ = response;
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
        {
            return null;
        }

        if (response.StatusCode == HttpStatusCode.Forbidden && !IsRateLimited(response))
        {
            return null;
        }

        if (response.StatusCode == HttpStatusCode.Forbidden || response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
        {
            throw new GitHubUnavailableException($"GitHub returned {(int)response.StatusCode}.");
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }
}
