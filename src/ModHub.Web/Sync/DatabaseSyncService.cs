using Microsoft.EntityFrameworkCore;
using ModDb.Models;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Meta;

namespace ModHub.Web.Sync;

public sealed record SyncResult(bool NotModified, int Upserted, int Removed, string? Error)
{
    public bool IsSuccess => Error is null;
}

public sealed record SyncStatus(DateTimeOffset At, SyncResult Result);

public interface IDatabaseSyncService
{
    SyncStatus? LastStatus { get; }

    Task<SyncResult> SyncAsync(bool force = false, CancellationToken ct = default);
}

public sealed class DatabaseSyncService(
    IDatabaseSource source,
    IDbContextFactory<ModHubDbContext> factory,
    IMetaIndexService meta,
    TimeProvider time,
    ILogger<DatabaseSyncService> logger) : IDatabaseSyncService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _etag;

    public SyncStatus? LastStatus { get; private set; }

    public async Task<SyncResult> SyncAsync(bool force = false, CancellationToken ct = default)
    {
        var result = await RunAsync(force, ct);
        LastStatus = new SyncStatus(time.GetUtcNow(), result);
        return result;
    }

    private async Task<SyncResult> RunAsync(bool force, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var fetched = await source.FetchAsync(force ? null : _etag, ct);
            if (fetched.NotModified || fetched.Json is null)
            {
                return new SyncResult(true, 0, 0, null);
            }

            var database = ModDbJson.DeserializeModDatabase(fetched.Json);
            if (!database.IsSchemaSupported)
            {
                return new SyncResult(false, 0, 0, $"Unsupported database schema version {database.SchemaVersion}.");
            }

            var (upserted, removed) = await ApplyAsync(database, ct);
            _etag = fetched.ETag;
            meta.Invalidate();
            return new SyncResult(false, upserted, removed, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or ModDbJsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Database sync failed");
            return new SyncResult(false, 0, 0, ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(int Upserted, int Removed)> ApplyAsync(ModDatabase database, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = time.GetUtcNow();
        var existing = await db.Snapshots.ToDictionaryAsync(s => s.Id, ct);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var mod in database.Mods)
        {
            seen.Add(mod.Id);
            if (!existing.TryGetValue(mod.Id, out var snapshot))
            {
                snapshot = new ModSnapshot
                {
                    Id = mod.Id,
                    Repo = mod.Repo,
                    Name = mod.Name,
                    Author = mod.Author,
                    DatabaseModJson = string.Empty,
                };
                db.Snapshots.Add(snapshot);
            }

            snapshot.Repo = mod.Repo;
            snapshot.Name = mod.Name;
            snapshot.Author = mod.Author;
            snapshot.Description = mod.Description;
            snapshot.IconUrl = mod.Icon;
            snapshot.Tags = mod.Tags.ToList();
            snapshot.Downloads = mod.Downloads;
            snapshot.LatestVersion = LatestVersion(mod);
            snapshot.DatabaseModJson = ModDbJson.SerializeDatabaseMod(mod);
            snapshot.IsHiddenInDatabase = mod.Hidden;
            snapshot.IsRemoved = false;
            snapshot.SyncedAt = now;
        }

        var removed = 0;
        foreach (var snapshot in existing.Values.Where(s => !seen.Contains(s.Id) && !s.IsRemoved))
        {
            snapshot.IsRemoved = true;
            snapshot.SyncedAt = now;
            removed++;
        }

        await db.SaveChangesAsync(ct);
        return (database.Mods.Count, removed);
    }

    private static string? LatestVersion(DatabaseMod mod)
    {
        string? best = null;
        SemVersion? bestParsed = null;
        foreach (var version in mod.Versions)
        {
            if (!SemVersion.TryParse(version.Version, out var parsed) || parsed is null)
            {
                continue;
            }

            if (bestParsed is null || parsed.CompareTo(bestParsed) > 0)
            {
                bestParsed = parsed;
                best = version.Version;
            }
        }

        return best ?? mod.Versions.FirstOrDefault()?.Version;
    }
}
