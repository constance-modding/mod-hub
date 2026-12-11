using System.Net;
using Microsoft.Extensions.Options;
using ModHub.Web.Options;

namespace ModHub.Web.Sync;

public sealed class HttpDatabaseSource(HttpClient http, IOptions<SiteOptions> options) : IDatabaseSource
{
    public async Task<DatabaseFetchResult> FetchAsync(string? etag, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, options.Value.DatabaseUrl);
        if (!string.IsNullOrEmpty(etag))
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", etag);
        }

        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            return new DatabaseFetchResult(true, null, etag);
        }

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct);
        return new DatabaseFetchResult(false, json, response.Headers.ETag?.ToString());
    }
}
