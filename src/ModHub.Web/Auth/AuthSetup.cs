using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.Extensions.Options;
using ModHub.Web.Common;
using ModHub.Web.GitHub;
using ModHub.Web.Options;
using System.Security.Claims;

namespace ModHub.Web.Auth;

public static class AuthSetup
{
    public const string GitHubScheme = "GitHub";

    public static void AddModHubAuthentication(this IServiceCollection services, GitHubOptions gitHub, bool secureCookies = false)
    {
        services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = GitHubScheme;
            })
            .AddCookie(options =>
            {
                options.Cookie.Name = "modhub.auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = TimeSpan.FromDays(30);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = ValidatePrincipalAsync;
                options.Events.OnRedirectToAccessDenied = ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            })
            .AddOAuth(GitHubScheme, options =>
            {
                options.ClientId = gitHub.IsConfigured ? gitHub.ClientId! : "unconfigured";
                options.ClientSecret = gitHub.IsConfigured ? gitHub.ClientSecret! : "unconfigured";
                options.AuthorizationEndpoint = "https://github.com/login/oauth/authorize";
                options.TokenEndpoint = "https://github.com/login/oauth/access_token";
                options.UserInformationEndpoint = "https://api.github.com/user";
                options.CallbackPath = "/signin-github";
                options.Events = new OAuthEvents { OnCreatingTicket = OnCreatingTicketAsync };
            });
        services.AddAuthorization();
        services.AddCascadingAuthenticationState();
    }

    private static async Task OnCreatingTicketAsync(OAuthCreatingTicketContext context)
    {
        var token = context.AccessToken ?? throw new InvalidOperationException("GitHub returned no access token.");
        var api = context.HttpContext.RequestServices.GetRequiredService<IGitHubApi>();
        var info = await api.GetUserAsync(token, context.HttpContext.RequestAborted)
            ?? throw new InvalidOperationException("GitHub user lookup failed.");
        var isAdmin = await context.HttpContext.RequestServices.GetRequiredService<IAdminPolicy>()
            .ResolveAtLoginAsync(info, context.HttpContext.RequestAborted);
        var user = await context.HttpContext.RequestServices.GetRequiredService<IUserStore>()
            .UpsertAsync(info, isAdmin, context.HttpContext.RequestAborted);

        var identity = context.Identity ?? throw new InvalidOperationException("Missing identity.");
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Name, user.Login));
        identity.AddClaim(new Claim(ActingUser.GitHubIdClaim, user.GitHubId.ToString()));
        identity.AddClaim(new Claim(ActingUser.TokenClaim, token));
        if (!string.IsNullOrEmpty(user.AvatarUrl))
        {
            identity.AddClaim(new Claim(ActingUser.AvatarClaim, user.AvatarUrl));
        }

        if (user.IsAdmin)
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, ActingUser.AdminRole));
        }
    }

    private static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var acting = ActingUser.FromPrincipal(context.Principal);
        if (acting is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
            return;
        }

        var services = context.HttpContext.RequestServices;
        var user = await services.GetRequiredService<IUserStore>().GetAsync(acting.Id, context.HttpContext.RequestAborted);
        if (user is null || services.GetRequiredService<IAdminPolicy>().IsAdmin(user.GitHubId, user.Login, user.IsAdmin) != acting.IsAdmin)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
            return;
        }

        if (user.IsBanned && context.Principal?.Identity is ClaimsIdentity identity && !identity.HasClaim(c => c.Type == ActingUser.BannedClaim))
        {
            identity.AddClaim(new Claim(ActingUser.BannedClaim, "1"));
        }
    }
}
