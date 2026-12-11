using ModHub.Web.Content;

namespace ModHub.Web.Ui;

public enum ModSort
{
    Downloads,
    Rating,
    Updated,
    Name,
}

public sealed record ModQuery(string? Search, string? Tag, ModSort Sort, int Page)
{
    public const int PageSize = 24;

    public static ModQuery Parse(string? search, string? tag, string? sort, int? page) => new(
        string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
        string.IsNullOrWhiteSpace(tag) ? null : tag.Trim(),
        Enum.TryParse<ModSort>(sort, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : ModSort.Downloads,
        Math.Max(1, page ?? 1));

    public string ToQueryString(int? page = null, string? tag = null, bool clearTag = false)
    {
        var parts = new List<string>();
        if (Search is not null)
        {
            parts.Add("q=" + Uri.EscapeDataString(Search));
        }

        var effectiveTag = clearTag ? null : tag ?? Tag;
        if (effectiveTag is not null)
        {
            parts.Add("tag=" + Uri.EscapeDataString(effectiveTag));
        }

        if (Sort != ModSort.Downloads)
        {
            parts.Add("sort=" + Sort.ToString().ToLowerInvariant());
        }

        var targetPage = page ?? Page;
        if (targetPage > 1)
        {
            parts.Add("page=" + targetPage);
        }

        return parts.Count == 0 ? "" : "?" + string.Join('&', parts);
    }

    public ModListPage Apply(IEnumerable<ModListItem> mods)
    {
        var filtered = mods;
        if (Search is not null)
        {
            filtered = filtered.Where(m =>
                m.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || m.Author.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || (m.Summary?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (Tag is not null)
        {
            filtered = filtered.Where(m => m.Tags.Contains(Tag, StringComparer.OrdinalIgnoreCase));
        }

        var ordered = Sort switch
        {
            ModSort.Rating => filtered.OrderByDescending(m => m.RatingCount > 0 ? m.RatingAverage : -1).ThenByDescending(m => m.RatingCount),
            ModSort.Updated => filtered.OrderByDescending(m => m.UpdatedAt),
            ModSort.Name => filtered.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase),
            _ => filtered.OrderByDescending(m => m.Downloads),
        };

        var all = ordered.ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var pages = Math.Max(1, (int)Math.Ceiling(all.Count / (double)PageSize));
        var current = Math.Min(Page, pages);
        return new ModListPage(all.Skip((current - 1) * PageSize).Take(PageSize).ToList(), all.Count, current, pages);
    }
}

public sealed record ModListPage(IReadOnlyList<ModListItem> Items, int Total, int Page, int Pages);
