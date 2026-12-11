using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using ModHub.Web.Options;

namespace ModHub.Web.Auth;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/auth/login", (HttpContext http, IOptions<GitHubOptions> gitHub, string? returnUrl) =>
        {
            var target = IsLocalUrl(returnUrl) ? returnUrl! : "/";
            if (!gitHub.Value.IsConfigured)
            {
                return Results.Redirect("/?login=unavailable");
            }

            return Results.Challenge(new AuthenticationProperties { RedirectUri = target }, [AuthSetup.GitHubScheme]);
        });

        app.MapPost("/auth/logout", async (HttpContext http, IAntiforgery antiforgery) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(http);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }

            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            var returnUrl = http.Request.HasFormContentType ? (string?)http.Request.Form["returnUrl"] : null;
            return Results.LocalRedirect(ReturnUrl.ForLogout(returnUrl));
        });
    }

    public static bool IsLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Any(c => c < ' ' || c == '\x7f' || c == '\\');
}
