using ModDb.Models;
using ModHub.Web.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ModHub.Tests;

public class SyncTests
{
    private sealed class FakeSource : IDatabaseSource
    {
        public string Json { get; set; } = "{}";
        public string? ETag { get; set; } = "\"v1\"";
        public string? LastEtagSent { get; private set; }

        public Task<DatabaseFetchResult> FetchAsync(string? etag, CancellationToken ct = default)
        {
            LastEtagSent = etag;
            return Task.FromResult(etag is not null && etag == ETag
                ? new DatabaseFetchResult(true, null, etag)
                : new DatabaseFetchResult(false, Json, ETag));
        }
    }

    private static string Db(params string[] ids) => ModDbJson.SerializeModDatabase(new ModDatabase
    {
        Mods = ids.Select(id => new DatabaseMod
        {
            Id = id,
            Name = id,
            Author = "a",
            Repo = "o/" + id,
            Hidden = id == "hidden",
            Versions =
            [
                new DatabaseModVersion { Version = "1.0.0", Url = "https://x/1", Sha256 = "aa" },
                new DatabaseModVersion { Version = "1.10.0", Url = "https://x/2", Sha256 = "bb" },
                new DatabaseModVersion { Version = "1.2.0", Url = "https://x/3", Sha256 = "cc" },
            ],
        }).ToList(),
    });

    [Fact]
    public async Task Sync_UpsertsAndFlagsRemovedMods()
    {
        using var env = new TestEnv();
        var source = new FakeSource { Json = Db("one", "two", "hidden") };
        var sync = new DatabaseSyncService(source, env, env.Meta, env.Time, NullLogger<DatabaseSyncService>.Instance);

        var first = await sync.SyncAsync();
        Assert.True(first.IsSuccess);
        Assert.Equal(3, first.Upserted);

        using (var db = env.CreateDbContext())
        {
            var one = await db.Snapshots.SingleAsync(s => s.Id == "one");
            Assert.Equal("1.10.0", one.LatestVersion);
            Assert.True((await db.Snapshots.SingleAsync(s => s.Id == "hidden")).IsHiddenInDatabase);
            one.RatingAverage = 4;
            one.RatingCount = 2;
            db.Pages.Add(new ModHub.Web.Data.Entities.ModPage { ModId = "two", Summary = "kept" });
            await db.SaveChangesAsync();
        }

        source.Json = Db("one");
        source.ETag = "\"v2\"";
        var second = await sync.SyncAsync();

        Assert.Equal(2, second.Removed);
        Assert.Equal("\"v1\"", source.LastEtagSent);
        using (var db = env.CreateDbContext())
        {
            Assert.True((await db.Snapshots.SingleAsync(s => s.Id == "two")).IsRemoved);
            Assert.Equal(4, (await db.Snapshots.SingleAsync(s => s.Id == "one")).RatingAverage);
            Assert.Equal("kept", (await db.Pages.SingleAsync(p => p.ModId == "two")).Summary);
        }

        var third = await sync.SyncAsync();
        Assert.True(third.NotModified);
    }

    [Fact]
    public async Task Sync_ListingHidesRemovedAndHiddenMods()
    {
        using var env = new TestEnv();
        var source = new FakeSource { Json = Db("one", "hidden") };
        var sync = new DatabaseSyncService(source, env, env.Meta, env.Time, NullLogger<DatabaseSyncService>.Instance);
        await sync.SyncAsync();

        var list = await env.Pages.ListAsync();

        Assert.Equal("one", Assert.Single(list).Id);
    }
}
