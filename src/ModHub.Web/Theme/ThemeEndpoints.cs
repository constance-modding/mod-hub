using Microsoft.Net.Http.Headers;

namespace ModHub.Web.Theme;

public static class ThemeEndpoints
{
    private const string Immutable = "public, max-age=31536000, immutable";

    public static void MapThemeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/theme.css", (HttpContext http, SiteTheme theme) =>
        {
            http.Response.Headers.CacheControl = Immutable;
            if (NotModified(http, theme.CssETag))
            {
                return Results.StatusCode(StatusCodes.Status304NotModified);
            }

            http.Response.Headers.ETag = theme.CssETag;
            return Results.Text(theme.Css, "text/css; charset=utf-8");
        });

        app.MapGet("/theme/{name}", (string name, HttpContext http, SiteTheme theme) =>
        {
            if (theme.Get(name) is not { } asset)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = Immutable;
            if (NotModified(http, asset.ETag))
            {
                return Results.StatusCode(StatusCodes.Status304NotModified);
            }

            http.Response.Headers.ETag = asset.ETag;
            return Results.File(asset.Bytes, asset.ContentType);
        });
    }

    private static bool NotModified(HttpContext http, string etag) =>
        http.Request.Headers[HeaderNames.IfNoneMatch].ToString() == etag;
}
