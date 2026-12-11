using Microsoft.EntityFrameworkCore;
using ModDb.Models;
using ModHub.Web.Common;
using ModHub.Web.Data;
using ModHub.Web.Data.Entities;
using ModHub.Web.Markdown;
using ModHub.Web.Meta;
using ModHub.Web.Permissions;

namespace ModHub.Web.Content;

public interface IModPageService
{
    Task<IReadOnlyList<ModListItem>> ListAsync(CancellationToken ct = default);

    Task<ModPageView?> GetAsync(string modId, bool includeNonPublic = false, CancellationToken ct = default);

    Task<Result> UpdateAsync(ActingUser? user, string modId, ModPageUpdate update, CancellationToken ct = default);
}

public sealed class ModPageService(
    IDbContextFactory<ModHubDbContext> factory,
    IModPermissionService permissions,
    IMetaIndexService meta,
    TimeProvider time) : IModPageService
{
    public const int MaxSummary = 200;
    public const int MaxDescription = 50_000;
    private const int MaxLink = 300;

    public async Task<IReadOnlyList<ModListItem>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var snapshots = await db.Snapshots.AsNoTracking().Where(s => !s.IsRemoved && !s.IsHiddenInDatabase).ToListAsync(ct);
        var pages = await db.Pages.AsNoTracking().ToDictionaryAsync(p => p.ModId, ct);
        return snapshots
            .Where(s => !pages.TryGetValue(s.Id, out var p) || !p.IsHidden)
            .Select(s =>
            {
                pages.TryGetValue(s.Id, out var page);
                return new ModListItem(
                    s.Id, s.Name, s.Author, page?.Summary ?? s.Description, s.IconUrl, s.Tags, s.Downloads,
                    s.LatestVersion, s.RatingAverage, s.RatingCount, page?.UpdatedAt ?? s.SyncedAt);
            })
            .OrderByDescending(m => m.Downloads)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<ModPageView?> GetAsync(string modId, bool includeNonPublic = false, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var snapshot = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == modId, ct);
        if (snapshot is null)
        {
            return null;
        }

        var page = await db.Pages.AsNoTracking().FirstOrDefaultAsync(p => p.ModId == modId, ct);
        if (!includeNonPublic && !Visibility.IsPublic(snapshot, page))
        {
            return null;
        }

        var images = await db.Images.AsNoTracking().Where(i => i.ModId == modId).OrderBy(i => i.Order).ThenBy(i => i.Id).ToListAsync(ct);
        var banner = page?.BannerImageId is { } bannerId ? images.FirstOrDefault(i => i.Id == bannerId) : null;

        DatabaseMod? mod = null;
        try
        {
            mod = ModDbJson.DeserializeDatabaseMod(snapshot.DatabaseModJson);
        }
        catch (ModDbJsonException)
        {
        }

        return new ModPageView(
            snapshot.Id, snapshot.Name, snapshot.Author, snapshot.Repo, snapshot.Description, snapshot.IconUrl,
            snapshot.Tags, snapshot.Downloads, snapshot.LatestVersion, mod,
            page?.Summary, page?.DescriptionMarkdown,
            new ModLinksView(page?.Website, page?.Discord, page?.Wiki, page?.Issues, page?.Nexus),
            banner is null ? null : ToView(banner),
            images.Where(i => i.Kind == ModImageKind.Screenshot).Select(ToView).ToList(),
            snapshot.RatingAverage, snapshot.RatingCount, snapshot.CommentCount,
            snapshot.IsRemoved, page?.IsHidden ?? false, page is not null,
            page?.UpdatedAt ?? snapshot.SyncedAt);
    }

    public async Task<Result> UpdateAsync(ActingUser? user, string modId, ModPageUpdate update, CancellationToken ct = default)
    {
        if (user is null)
        {
            return Result.Fail(ServiceError.Unauthenticated, "Login required.");
        }

        if (!await permissions.CanEditAsync(user, modId, ct))
        {
            return Result.Fail(ServiceError.Forbidden, "You cannot edit this mod page.");
        }

        var summary = Normalize(update.Summary);
        var description = update.DescriptionMarkdown?.Trim();
        if (summary is { Length: > MaxSummary })
        {
            return Result.Fail(ServiceError.Invalid, $"Summary is limited to {MaxSummary} characters.");
        }

        if (description is { Length: > MaxDescription })
        {
            return Result.Fail(ServiceError.Invalid, $"Description is limited to {MaxDescription} characters.");
        }

        foreach (var link in new[] { update.Links.Website, update.Links.Discord, update.Links.Wiki, update.Links.Issues, update.Links.Nexus })
        {
            if (!string.IsNullOrWhiteSpace(link) && !IsValidLink(link.Trim()))
            {
                return Result.Fail(ServiceError.Invalid, "Links must be absolute http(s) URLs of at most 300 characters.");
            }
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var page = await db.Pages.FirstOrDefaultAsync(p => p.ModId == modId, ct);
        if (page is null)
        {
            page = new ModPage { ModId = modId };
            db.Pages.Add(page);
        }

        page.Summary = summary;
        page.DescriptionMarkdown = string.IsNullOrEmpty(description) ? null : description;
        page.Website = Normalize(update.Links.Website);
        page.Discord = Normalize(update.Links.Discord);
        page.Wiki = Normalize(update.Links.Wiki);
        page.Issues = Normalize(update.Links.Issues);
        page.Nexus = Normalize(update.Links.Nexus);
        page.UpdatedAt = time.GetUtcNow();
        page.UpdatedByUserId = user.Id;
        Audit.Add(db, time, user.Id, "page.update", "Page", modId);
        await db.SaveChangesAsync(ct);
        meta.Invalidate();
        return Result.Ok();
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsValidLink(string value) =>
        value.Length <= MaxLink
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https";

    internal static ModImageView ToView(ModImage image) =>
        new(image.Id, image.Hash, MediaUrls.Original(image.Hash), MediaUrls.Thumb(image.Hash), image.Caption, image.Order, image.Width, image.Height);
}
