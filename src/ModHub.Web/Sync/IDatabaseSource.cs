namespace ModHub.Web.Sync;

public sealed record DatabaseFetchResult(bool NotModified, string? Json, string? ETag);

public interface IDatabaseSource
{
    Task<DatabaseFetchResult> FetchAsync(string? etag, CancellationToken ct = default);
}
