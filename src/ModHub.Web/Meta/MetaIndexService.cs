using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModDb.Models;
using ModHub.Web.Content;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Options;
using System.Security.Cryptography;
using System.Text;

namespace ModHub.Web.Meta;

public sealed record MetaIndexSnapshot(ModMetaIndex Index, string Json, string ETag);

public interface IMetaIndexService
{
    Task<MetaIndexSnapshot> GetIndexAsync(CancellationToken ct = default);

    Task<ModMeta?> GetModAsync(string modId, CancellationToken ct = default);

    void Invalidate();
}

public sealed class MetaIndexService(
    IDbContextFactory<ModHubDbContext> factory,
    IOptions<SiteOptions> options,
    TimeProvider time) : IMetaIndexService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile MetaIndexSnapshot? _cached;

    private int _generation;

    public void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        _cached = null;
    }

    public async Task<MetaIndexSnapshot> GetIndexAsync(CancellationToken ct = default)
    {
        var cached = _cached;
        if (cached is not null)
        {
            return cached;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (_cached is { } existing)
            {
                return existing;
            }

            var generation = Volatile.Read(ref _generation);
            var built = await BuildAsync(ct);
            if (generation == Volatile.Read(ref _generation))
            {
                _cached = built;
            }

            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ModMeta?> GetModAsync(string modId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var snapshot = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == modId, ct);
        if (snapshot is null)
        {
            return null;
        }

        var page = await db.Pages.AsNoTracking().FirstOrDefaultAsync(p => p.ModId == modId, ct);
        if (!Visibility.IsPublic(snapshot, page))
        {
            return null;
        }

        var images = await db.Images.AsNoTracking().Where(i => i.ModId == modId).ToListAsync(ct);
        return Build(snapshot, page, images);
    }

    private async Task<MetaIndexSnapshot> BuildAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var snapshots = await db.Snapshots.AsNoTracking()
            .Where(s => !s.IsRemoved && !s.IsHiddenInDatabase)
            .OrderBy(s => s.Id)
            .ToListAsync(ct);
        var pages = await db.Pages.AsNoTracking().ToDictionaryAsync(p => p.ModId, ct);
        var images = (await db.Images.AsNoTracking().ToListAsync(ct)).ToLookup(i => i.ModId);

        var mods = new Dictionary<string, ModMeta>(StringComparer.Ordinal);
        foreach (var snapshot in snapshots)
        {
            pages.TryGetValue(snapshot.Id, out var page);
            if (page is { IsHidden: true })
            {
                continue;
            }

            if (page is null && snapshot.RatingCount == 0 && snapshot.CommentCount == 0)
            {
                continue;
            }

            mods[snapshot.Id] = Build(snapshot, page, images[snapshot.Id].ToList());
        }

        var stable = new ModMetaIndex { GeneratedAt = DateTimeOffset.UnixEpoch, Mods = mods };
        var etag = "\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ModDbJson.SerializeModMetaIndex(stable))))[..32] + "\"";
        var index = new ModMetaIndex { GeneratedAt = time.GetUtcNow(), Mods = mods };
        return new MetaIndexSnapshot(index, ModDbJson.SerializeModMetaIndex(index), etag);
    }

    private ModMeta Build(ModSnapshot snapshot, ModPage? page, IReadOnlyList<ModImage> images)
    {
        var banner = page?.BannerImageId is { } bannerId ? images.FirstOrDefault(i => i.Id == bannerId) : null;
        return new ModMeta
        {
            Id = snapshot.Id,
            Summary = page?.Summary,
            DescriptionMarkdown = page?.DescriptionMarkdown,
            Links = new ModMetaLinks
            {
                Website = page?.Website,
                Discord = page?.Discord,
                Wiki = page?.Wiki,
                Issues = page?.Issues,
                Nexus = page?.Nexus,
            },
            Banner = banner is null ? null : ToImage(banner),
            Screenshots = images.Where(i => i.Kind == ModImageKind.Screenshot).OrderBy(i => i.Order).ThenBy(i => i.Id).Select(ToImage).ToList(),
            Rating = new ModRating { Average = Math.Round(snapshot.RatingAverage, 2), Count = snapshot.RatingCount },
            CommentCount = snapshot.CommentCount,
            PageUrl = $"{BaseUrl}/mods/{Uri.EscapeDataString(snapshot.Id)}",
            UpdatedAt = page?.UpdatedAt ?? LatestPublishedAt(snapshot),
        };
    }

    private ModMetaImage ToImage(ModImage image) => new()
    {
        Url = BaseUrl + MediaUrls.Original(image.Hash),
        ThumbUrl = BaseUrl + MediaUrls.Thumb(image.Hash),
        Caption = image.Caption,
        Width = image.Width,
        Height = image.Height,
    };

    private string BaseUrl => options.Value.BaseUrl.TrimEnd('/');

    private static DateTimeOffset LatestPublishedAt(ModSnapshot snapshot)
    {
        try
        {
            var mod = ModDbJson.DeserializeDatabaseMod(snapshot.DatabaseModJson);
            return mod.Versions.Count == 0 ? DateTimeOffset.UnixEpoch : mod.Versions.Max(v => v.PublishedAt);
        }
        catch (ModDbJsonException)
        {
            return DateTimeOffset.UnixEpoch;
        }
    }
}
