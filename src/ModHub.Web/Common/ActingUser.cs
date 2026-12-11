using System.Security.Claims;

namespace ModHub.Web.Common;

public sealed record ActingUser(int Id, long GitHubId, string Login, bool IsAdmin, string? Token, bool IsBanned = false, string? AvatarUrl = null)
{
    public const string GitHubIdClaim = "urn:modhub:github_id";
    public const string AvatarClaim = "urn:modhub:avatar";
    public const string TokenClaim = "urn:modhub:token";
    public const string AdminRole = "Admin";
    public const string BannedClaim = "urn:modhub:banned";

    public static ActingUser? FromPrincipal(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var gitHubId = principal.FindFirstValue(GitHubIdClaim);
        if (!int.TryParse(id, out var userId) || !long.TryParse(gitHubId, out var ghId))
        {
            return null;
        }

        return new ActingUser(
            userId,
            ghId,
            principal.FindFirstValue(ClaimTypes.Name) ?? string.Empty,
            principal.IsInRole(AdminRole),
            principal.FindFirstValue(TokenClaim),
            principal.HasClaim(c => c.Type == BannedClaim),
            principal.FindFirstValue(AvatarClaim));
    }
}
