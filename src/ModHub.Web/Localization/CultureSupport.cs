using System.Globalization;
using Microsoft.AspNetCore.Localization;
using ModHub.Web.Auth;

namespace ModHub.Web.Localization;

public static class CultureSupport
{
    public static readonly string[] Supported = ["en", "fr"];

    public static void AddCultureSupport(this IServiceCollection services)
    {
        services.AddLocalization();
        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.SetDefaultCulture("en");
            options.AddSupportedCultures(Supported);
            options.AddSupportedUICultures(Supported);
            options.RequestCultureProviders = [new CookieRequestCultureProvider(), new AcceptLanguageHeaderRequestCultureProvider()];
        });
    }

    public static void MapCultureEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/culture/set", (string culture, string? returnUrl, HttpContext http) =>
        {
            if (Supported.Contains(culture, StringComparer.OrdinalIgnoreCase))
            {
                http.Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture.ToLowerInvariant())),
                    new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax, Path = "/" });
            }

            var target = AuthEndpoints.IsLocalUrl(returnUrl) ? returnUrl! : "/";
            return Results.LocalRedirect(target);
        });
    }

    public static bool IsFrench => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
}
