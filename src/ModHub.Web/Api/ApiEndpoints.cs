using Microsoft.Net.Http.Headers;
using ModDb.Models;
using ModHub.Web.Content;
using ModHub.Web.Media;
using ModHub.Web.Meta;

namespace ModHub.Web.Api;

public static class ApiEndpoints
{
    public const string PublicReadPolicy = "PublicRead";

    public static void MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/meta.json", async (HttpContext http, IMetaIndexService meta, CancellationToken ct) =>
        {
            var snapshot = await meta.GetIndexAsync(ct);
            http.Response.Headers.CacheControl = "public, max-age=300";
            http.Response.Headers.ETag = snapshot.ETag;
            if (http.Request.Headers.IfNoneMatch.Any(v => v is not null && v.Split(',').Select(t => t.Trim()).Contains(snapshot.ETag)))
            {
                return Results.StatusCode(StatusCodes.Status304NotModified);
            }

            return Results.Text(snapshot.Json, "application/json");
        }).RequireCors(PublicReadPolicy);

        app.MapGet("/api/v1/mods", async (IModPageService pages, CancellationToken ct) =>
        {
            var mods = await pages.ListAsync(ct);
            return mods.Select(m => new
            {
                id = m.Id,
                name = m.Name,
                summary = m.Summary,
                icon = m.IconUrl,
                rating = new { average = Math.Round(m.RatingAverage, 2), count = m.RatingCount },
                downloads = m.Downloads,
                tags = m.Tags,
            });
        }).RequireCors(PublicReadPolicy);

        app.MapGet("/api/v1/mods/{id}", async (string id, IMetaIndexService meta, CancellationToken ct) =>
        {
            var mod = await meta.GetModAsync(id, ct);
            return mod is null ? Results.NotFound() : Results.Text(ModDbJson.SerializeModMeta(mod), "application/json");
        }).RequireCors(PublicReadPolicy);

        app.MapGet("/media/{name}", (string name, HttpContext http, IImageStore store) =>
        {
            var file = store.ResolveFile(name);
            if (file is null)
            {
                return Results.NotFound();
            }

            http.Response.Headers[HeaderNames.CacheControl] = "public, max-age=31536000, immutable";
            return Results.File(file, "image/webp");
        });

        app.MapGet("/healthz", () => Results.Text("ok"));
    }
}
