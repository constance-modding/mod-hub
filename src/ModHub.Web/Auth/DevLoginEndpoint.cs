using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using ModHub.Web.Common;
using ModHub.Web.GitHub;

namespace ModHub.Web.Auth;

public static class DevLoginEndpoint
{
    public static void MapDevLogin(this WebApplication app)
    {
        var site = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Options.SiteOptions>>().Value;
        if (!app.Environment.IsDevelopment() || !site.EnableDevLogin)
        {
            return;
        }

        app.Logger.LogWarning("Site:EnableDevLogin is on: /auth/dev-login lets anyone sign in as any user. Development only.");

        app.MapGet("/auth/dev-login", async (HttpContext http, IUserStore users, string login, long? id, int? ageDays, string? returnUrl) =>
        {
            var gitHubId = id ?? login.Aggregate(100_000L, (hash, c) => (hash * 31 + c) % 1_000_000_000L);
            var user = await users.UpsertAsync(
                new GitHubUserInfo(gitHubId, login, null, DateTimeOffset.UtcNow.AddDays(-(ageDays ?? 400))),
                site.IsAdminLogin(login) || site.IsAdminId(gitHubId));
            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(ClaimTypes.Name, user.Login),
                    new Claim(ActingUser.GitHubIdClaim, user.GitHubId.ToString()),
                    new Claim(ActingUser.TokenClaim, "dev-token"),
                    .. user.IsAdmin ? [new Claim(ClaimTypes.Role, ActingUser.AdminRole)] : Array.Empty<Claim>(),
                ],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            return Results.LocalRedirect(AuthEndpoints.IsLocalUrl(returnUrl) ? returnUrl! : "/");
        });
    }
}
