using Microsoft.EntityFrameworkCore;
using ModHub.Web.Auth;
using ModHub.Web.Common;
using ModHub.Web.GitHub;

namespace ModHub.Tests;

public class SecurityTests
{
    [Theory]
    [InlineData("/", true)]
    [InlineData("/mods/a?x=1", true)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("/\t/evil.example", false)]
    [InlineData("/\r\n/evil.example", false)]
    [InlineData("/a\0b", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsLocalUrl_RejectsUnsafeTargets(string? url, bool expected) =>
        Assert.Equal(expected, AuthEndpoints.IsLocalUrl(url));

    [Fact]
    public async Task ModAuthor_CannotUnhideAdminHiddenComment()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: true, Admin: false);
        var player = env.AddUser("player") with { Token = "t" };
        var admin = env.AddUser("boss", admin: true);
        var dev = env.AddUser("dev");
        var id = (await env.Comments.CreateAsync(player, "a.mod", "abuse")).Value!.Id;

        Assert.True((await env.Comments.SetHiddenAsync(admin, id, true)).IsSuccess);

        Assert.Equal(ServiceError.Forbidden, (await env.Comments.SetHiddenAsync(dev, id, false)).Error);
        Assert.Equal(ServiceError.Forbidden, (await env.Comments.SetHiddenAsync(dev, id, true)).Error);
        Assert.True((await env.Comments.SetHiddenAsync(admin, id, false)).IsSuccess);
    }

    [Fact]
    public async Task GitHubOutage_DoesNotThrowOrCacheDenial()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: true, Admin: false);
        var dev = env.AddUser("dev");

        env.GitHub.Unavailable = true;
        Assert.False(await env.Permissions.CanEditAsync(dev, "a.mod"));
        Assert.Empty(await env.Permissions.EditableModsAsync(dev));

        env.GitHub.Unavailable = false;
        Assert.True(await env.Permissions.CanEditAsync(dev, "a.mod"));
    }

    [Fact]
    public async Task AdminById_MatchesRegardlessOfLogin()
    {
        using var env = new TestEnv();
        env.Site.AdminIds = [42];
        var policy = new AdminPolicy(env, Microsoft.Extensions.Options.Options.Create(env.Site));

        Assert.True(await policy.ResolveAtLoginAsync(new GitHubUserInfo(42, "renamed", null, DateTimeOffset.UtcNow)));
        Assert.False(await policy.ResolveAtLoginAsync(new GitHubUserInfo(43, "renamed", null, DateTimeOffset.UtcNow)));
        Assert.True(policy.IsAdmin(42, "whatever", storedAdmin: false));
    }

    [Fact]
    public async Task AdminByLogin_IsBoundToFirstResolvedId()
    {
        using var env = new TestEnv();
        env.Site.Admins = ["Boss"];
        var policy = new AdminPolicy(env, Microsoft.Extensions.Options.Options.Create(env.Site));
        var original = new GitHubUserInfo(500, "boss", null, DateTimeOffset.UtcNow);
        var users = new UserStore(env, env.Time);

        Assert.True(await policy.ResolveAtLoginAsync(original));
        await users.UpsertAsync(original, true);

        Assert.False(await policy.ResolveAtLoginAsync(new GitHubUserInfo(501, "Boss", null, DateTimeOffset.UtcNow)));
        Assert.True(await policy.ResolveAtLoginAsync(original));
    }

    [Fact]
    public async Task Reconcile_ClearsAdminFlagsNoLongerConfigured()
    {
        using var env = new TestEnv();
        var old = env.AddUser("old-admin", admin: true);
        var kept = env.AddUser("kept", admin: true);
        env.Site.AdminIds = [kept.GitHubId];
        var policy = new AdminPolicy(env, Microsoft.Extensions.Options.Options.Create(env.Site));

        await policy.ReconcileAsync();

        using var db = env.CreateDbContext();
        Assert.False((await db.Users.SingleAsync(u => u.Id == old.Id)).IsAdmin);
        Assert.True((await db.Users.SingleAsync(u => u.Id == kept.Id)).IsAdmin);
    }
}
