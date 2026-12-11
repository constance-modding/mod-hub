namespace ModHub.Web.Options;

public sealed class SiteOptions
{
    public const string SectionName = "Site";

    public string BaseUrl { get; set; } = "http://localhost:5000";
    public string DatabaseUrl { get; set; } = "https://constance-modding.github.io/mod-db/database.json";
    public string? DataDirectory { get; set; }
    public string? ThemeDirectory { get; set; }
    public long[] AdminIds { get; set; } = [];
    public string[] Admins { get; set; } = [];
    public bool EnableDevLogin { get; set; }
    public string[] TrustedProxies { get; set; } = [];
    public int MinAccountAgeDays { get; set; } = 7;
    public int SyncIntervalMinutes { get; set; } = 10;

    public bool IsAdminId(long githubId) => AdminIds.Contains(githubId);

    public bool IsAdminLogin(string login) =>
        Admins.SelectMany(a => a.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Any(a => string.Equals(a, login, StringComparison.OrdinalIgnoreCase));
}
