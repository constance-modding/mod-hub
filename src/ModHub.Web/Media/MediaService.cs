using Microsoft.EntityFrameworkCore;
using ModHub.Web.Auth;
using ModHub.Web.Common;
using ModHub.Web.Content;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Meta;
using ModHub.Web.Permissions;

namespace ModHub.Web.Media;

public interface IMediaService
{
    Task<Result<ModImageView>> AddScreenshotAsync(ActingUser? user, string modId, Stream image, string? caption, CancellationToken ct = default);

    Task<Result<ModImageView>> SetBannerAsync(ActingUser? user, string modId, Stream image, CancellationToken ct = default);

    Task<Result> RemoveBannerAsync(ActingUser? user, string modId, CancellationToken ct = default);

    Task<Result> RemoveScreenshotAsync(ActingUser? user, string modId, int imageId, CancellationToken ct = default);

    Task<Result> ReorderScreenshotsAsync(ActingUser? user, string modId, IReadOnlyList<int> orderedImageIds, CancellationToken ct = default);

    Task<Result> SetCaptionAsync(ActingUser? user, string modId, int imageId, string? caption, CancellationToken ct = default);

    Task<int> CleanupOrphansAsync(CancellationToken ct = default);
}

public sealed class MediaService(
    IDbContextFactory<ModHubDbContext> factory,
    IImageStore store,
    IModPermissionService permissions,
    IActionLimiter limiter,
    IMetaIndexService meta,
    TimeProvider time) : IMediaService
{
    public const int MaxScreenshots = 12;
    public const int MaxCaption = 200;

    private readonly SemaphoreSlim _storeLock = new(1, 1);

    private async Task<IDisposable> LockStoreAsync(CancellationToken ct)
    {
        await _storeLock.WaitAsync(ct);
        return new Releaser(_storeLock);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    public async Task<Result<ModImageView>> AddScreenshotAsync(ActingUser? user, string modId, Stream image, string? caption, CancellationToken ct = default)
    {
        var gate = await GateAsync(user, modId, upload: true, ct);
        if (!gate.IsSuccess)
        {
            return Result<ModImageView>.From(gate);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var count = await db.Images.CountAsync(i => i.ModId == modId && i.Kind == ModImageKind.Screenshot, ct);
        if (count >= MaxScreenshots)
        {
            return Result<ModImageView>.Fail(ServiceError.Invalid, $"A mod can have at most {MaxScreenshots} screenshots.");
        }

        using var storeLock = await LockStoreAsync(ct);
        var stored = await store.StoreAsync(image, ct);
        if (!stored.IsSuccess)
        {
            return Result<ModImageView>.From(stored);
        }

        var order = count == 0 ? 0 : await db.Images.Where(i => i.ModId == modId && i.Kind == ModImageKind.Screenshot).MaxAsync(i => i.Order, ct) + 1;
        var row = new ModImage
        {
            ModId = modId,
            Kind = ModImageKind.Screenshot,
            Caption = NormalizeCaption(caption),
            Order = order,
            Width = stored.Value!.Width,
            Height = stored.Value.Height,
            Hash = stored.Value.Hash,
        };
        db.Images.Add(row);
        Audit.Add(db, time, user!.Id, "image.add", "Page", modId, row.Hash);
        await TouchAsync(db, modId, user.Id, ct);
        await db.SaveChangesAsync(ct);
        meta.Invalidate();
        return Result<ModImageView>.Ok(ModPageService.ToView(row));
    }

    public async Task<Result<ModImageView>> SetBannerAsync(ActingUser? user, string modId, Stream image, CancellationToken ct = default)
    {
        var gate = await GateAsync(user, modId, upload: true, ct);
        if (!gate.IsSuccess)
        {
            return Result<ModImageView>.From(gate);
        }

        using var storeLock = await LockStoreAsync(ct);
        var stored = await store.StoreAsync(image, ct);
        if (!stored.IsSuccess)
        {
            return Result<ModImageView>.From(stored);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var page = await TouchAsync(db, modId, user!.Id, ct);
        var previous = page.BannerImageId;
        var row = new ModImage
        {
            ModId = modId,
            Kind = ModImageKind.Banner,
            Width = stored.Value!.Width,
            Height = stored.Value.Height,
            Hash = stored.Value.Hash,
        };
        db.Images.Add(row);
        await db.SaveChangesAsync(ct);
        page.BannerImageId = row.Id;
        if (previous is { } oldId)
        {
            var old = await db.Images.FindAsync([oldId], ct);
            if (old is not null)
            {
                db.Images.Remove(old);
            }
        }

        Audit.Add(db, time, user.Id, "banner.set", "Page", modId, row.Hash);
        await db.SaveChangesAsync(ct);
        await CleanupCoreAsync(ct);
        meta.Invalidate();
        return Result<ModImageView>.Ok(ModPageService.ToView(row));
    }

    public async Task<Result> RemoveBannerAsync(ActingUser? user, string modId, CancellationToken ct = default)
    {
        var gate = await GateAsync(user, modId, upload: false, ct);
        if (!gate.IsSuccess)
        {
            return gate;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var page = await db.Pages.FirstOrDefaultAsync(p => p.ModId == modId, ct);
        if (page?.BannerImageId is not { } bannerId)
        {
            return Result.Ok();
        }

        page.BannerImageId = null;
        page.UpdatedAt = time.GetUtcNow();
        page.UpdatedByUserId = user!.Id;
        var row = await db.Images.FindAsync([bannerId], ct);
        if (row is not null)
        {
            db.Images.Remove(row);
        }

        Audit.Add(db, time, user.Id, "banner.remove", "Page", modId);
        await db.SaveChangesAsync(ct);
        await CleanupOrphansAsync(ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> RemoveScreenshotAsync(ActingUser? user, string modId, int imageId, CancellationToken ct = default)
    {
        var gate = await GateAsync(user, modId, upload: false, ct);
        if (!gate.IsSuccess)
        {
            return gate;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Images.FirstOrDefaultAsync(i => i.Id == imageId && i.ModId == modId && i.Kind == ModImageKind.Screenshot, ct);
        if (row is null)
        {
            return Result.Fail(ServiceError.NotFound, "Screenshot not found.");
        }

        db.Images.Remove(row);
        Audit.Add(db, time, user!.Id, "image.remove", "Page", modId, row.Hash);
        await TouchAsync(db, modId, user.Id, ct);
        await db.SaveChangesAsync(ct);
        await CleanupOrphansAsync(ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> ReorderScreenshotsAsync(ActingUser? user, string modId, IReadOnlyList<int> orderedImageIds, CancellationToken ct = default)
    {
        var gate = await GateAsync(user, modId, upload: false, ct);
        if (!gate.IsSuccess)
        {
            return gate;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.Images.Where(i => i.ModId == modId && i.Kind == ModImageKind.Screenshot).ToListAsync(ct);
        if (orderedImageIds.Count != rows.Count || !rows.Select(r => r.Id).Order().SequenceEqual(orderedImageIds.Order()))
        {
            return Result.Fail(ServiceError.Invalid, "The new order must list every screenshot exactly once.");
        }

        for (var i = 0; i < orderedImageIds.Count; i++)
        {
            rows.First(r => r.Id == orderedImageIds[i]).Order = i;
        }

        Audit.Add(db, time, user!.Id, "image.reorder", "Page", modId);
        await TouchAsync(db, modId, user.Id, ct);
        await db.SaveChangesAsync(ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<Result> SetCaptionAsync(ActingUser? user, string modId, int imageId, string? caption, CancellationToken ct = default)
    {
        var gate = await GateAsync(user, modId, upload: false, ct);
        if (!gate.IsSuccess)
        {
            return gate;
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Images.FirstOrDefaultAsync(i => i.Id == imageId && i.ModId == modId, ct);
        if (row is null)
        {
            return Result.Fail(ServiceError.NotFound, "Image not found.");
        }

        row.Caption = NormalizeCaption(caption);
        Audit.Add(db, time, user!.Id, "image.caption", "Page", modId, row.Caption);
        await TouchAsync(db, modId, user.Id, ct);
        await db.SaveChangesAsync(ct);
        meta.Invalidate();
        return Result.Ok();
    }

    public async Task<int> CleanupOrphansAsync(CancellationToken ct = default)
    {
        using var storeLock = await LockStoreAsync(ct);
        return await CleanupCoreAsync(ct);
    }

    private async Task<int> CleanupCoreAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var referenced = (await db.Images.Select(i => i.Hash).Distinct().ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var removed = 0;
        foreach (var hash in store.EnumerateHashes().ToList())
        {
            if (!referenced.Contains(hash))
            {
                store.Delete(hash);
                removed++;
            }
        }

        return removed;
    }

    private async Task<Result> GateAsync(ActingUser? user, string modId, bool upload, CancellationToken ct)
    {
        if (user is null)
        {
            return Result.Fail(ServiceError.Unauthenticated, "Login required.");
        }

        if (!await permissions.CanEditAsync(user, modId, ct))
        {
            return Result.Fail(ServiceError.Forbidden, "You cannot edit this mod page.");
        }

        if (upload && !limiter.TryAcquire(user.Id, LimitBucket.Upload))
        {
            return Result.Fail(ServiceError.RateLimited, "Too many uploads, try again later.");
        }

        return Result.Ok();
    }

    private async Task<ModPage> TouchAsync(ModHubDbContext db, string modId, int userId, CancellationToken ct)
    {
        var page = await db.Pages.FirstOrDefaultAsync(p => p.ModId == modId, ct);
        if (page is null)
        {
            page = new ModPage { ModId = modId };
            db.Pages.Add(page);
        }

        page.UpdatedAt = time.GetUtcNow();
        page.UpdatedByUserId = userId;
        return page;
    }

    private static string? NormalizeCaption(string? caption)
    {
        var trimmed = caption?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > MaxCaption ? trimmed[..MaxCaption] : trimmed;
    }
}
