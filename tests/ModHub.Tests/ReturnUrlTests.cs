using ModHub.Web.Auth;
using ModHub.Web.Ui;

namespace ModHub.Tests;

public class ReturnUrlTests
{
    [Theory]
    [InlineData("/mods?tag=map&sort=rating", "/mods?tag=map&sort=rating")]
    [InlineData("/mods/a.b#rating", "/mods/a.b#rating")]
    [InlineData("//evil.example", "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("/\\evil", "/")]
    [InlineData("", "/")]
    [InlineData(null, "/")]
    public void Normalize_only_keeps_local_urls(string? input, string expected) =>
        Assert.Equal(expected, ReturnUrl.Normalize(input));

    [Theory]
    [InlineData("/dashboard")]
    [InlineData("/me")]
    [InlineData("/admin?tab=users")]
    [InlineData("/mods/some.mod/edit")]
    [InlineData("/auth/login")]
    [InlineData("//evil.example")]
    public void ForLogout_falls_back_to_home_on_private_pages(string url) =>
        Assert.Equal("/", ReturnUrl.ForLogout(url));

    [Theory]
    [InlineData("/")]
    [InlineData("/mods?tag=map")]
    [InlineData("/mods/some.mod#comments")]
    [InlineData("/mods/some.mod")]
    public void ForLogout_keeps_public_pages(string url) =>
        Assert.Equal(url, ReturnUrl.ForLogout(url));

    [Theory]
    [InlineData("mods?tag=map#x", "/mods?tag=map")]
    [InlineData("", "/")]
    [InlineData("mods/a.b", "/mods/a.b")]
    public void FromRelative_keeps_query_and_drops_fragment(string relative, string expected) =>
        Assert.Equal(expected, ReturnUrl.FromRelative(relative));
}

public class RelativeTimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(10, RelativeUnit.JustNow, 0)]
    [InlineData(120, RelativeUnit.Minutes, 2)]
    [InlineData(3 * 3600, RelativeUnit.Hours, 3)]
    [InlineData(2 * 86400, RelativeUnit.Days, 2)]
    [InlineData(40 * 86400, RelativeUnit.Date, 0)]
    [InlineData(-30, RelativeUnit.JustNow, 0)]
    public void Compute_picks_the_unit(int secondsAgo, RelativeUnit unit, int count)
    {
        var age = RelativeTime.Compute(Now.AddSeconds(-secondsAgo), Now);
        Assert.Equal(unit, age.Unit);
        Assert.Equal(count, age.Count);
    }
}
