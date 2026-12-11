using ModDb.Models;

namespace ModHub.Web.Content;

public static class MediaUrls
{
    public static string Original(string hash) => $"/media/{hash}.webp";

    public static string Thumb(string hash) => $"/media/{hash}_thumb.webp";
}

public sealed record ModImageView(int Id, string Hash, string Url, string ThumbUrl, string? Caption, int Order, int Width, int Height);

public sealed record ModLinksView(string? Website, string? Discord, string? Wiki, string? Issues, string? Nexus);

public sealed record ModListItem(
    string Id,
    string Name,
    string Author,
    string? Summary,
    string? IconUrl,
    IReadOnlyList<string> Tags,
    long Downloads,
    string? LatestVersion,
    double RatingAverage,
    int RatingCount,
    DateTimeOffset UpdatedAt);

public sealed record ModPageView(
    string Id,
    string Name,
    string Author,
    string Repo,
    string? DatabaseDescription,
    string? IconUrl,
    IReadOnlyList<string> Tags,
    long Downloads,
    string? LatestVersion,
    DatabaseMod? DatabaseMod,
    string? Summary,
    string? DescriptionMarkdown,
    ModLinksView Links,
    ModImageView? Banner,
    IReadOnlyList<ModImageView> Screenshots,
    double RatingAverage,
    int RatingCount,
    int CommentCount,
    bool IsRemoved,
    bool IsHidden,
    bool HasPage,
    DateTimeOffset UpdatedAt);

public sealed record ModPageUpdate(string? Summary, string? DescriptionMarkdown, ModLinksView Links);
