using Microsoft.EntityFrameworkCore;
using ModHub.Web.Common;
using ModHub.Web.GitHub;

namespace ModHub.Tests;

public class CommunityTests
{
    private static TestEnv NewEnv()
    {
        var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: true, Admin: false);
        return env;
    }

    private static ActingUser Player(TestEnv env, string login, int age = 400)
    {
        var user = env.AddUser(login, age);
        return user with { Token = "player-token" };
    }

    [Fact]
    public async Task Rating_AggregatesAverageAndCount()
    {
        using var env = NewEnv();
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", false, false);
        var a = Player(env, "a");
        var b = Player(env, "b");

        Assert.True((await env.Ratings.SetAsync(a, "a.mod", 5)).IsSuccess);
        Assert.True((await env.Ratings.SetAsync(b, "a.mod", 2)).IsSuccess);
        Assert.True((await env.Ratings.SetAsync(b, "a.mod", 3)).IsSuccess);

        using var db = env.CreateDbContext();
        var snapshot = await db.Snapshots.SingleAsync();
        Assert.Equal(2, snapshot.RatingCount);
        Assert.Equal(4.0, snapshot.RatingAverage);

        await env.Ratings.RemoveAsync(a, "a.mod");
        using var db2 = env.CreateDbContext();
        Assert.Equal(3.0, (await db2.Snapshots.SingleAsync()).RatingAverage);
    }

    [Fact]
    public async Task Rating_OwnModIsRefused()
    {
        using var env = NewEnv();
        var dev = Player(env, "dev");

        var result = await env.Ratings.SetAsync(dev, "a.mod", 5);

        Assert.Equal(ServiceError.Forbidden, result.Error);
    }

    [Fact]
    public async Task Rating_AdminCanRateModsTheyDoNotAuthor()
    {
        using var env = NewEnv();
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", false, false);
        var admin = env.AddUser("boss", admin: true);

        Assert.True((await env.Ratings.SetAsync(admin, "a.mod", 4)).IsSuccess);
    }

    [Fact]
    public async Task Rating_OutOfRangeIsRefused()
    {
        using var env = NewEnv();
        var user = Player(env, "u");

        Assert.Equal(ServiceError.Invalid, (await env.Ratings.SetAsync(user, "a.mod", 6)).Error);
    }

    [Fact]
    public async Task NewAccounts_CannotRateOrComment()
    {
        using var env = NewEnv();
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", false, false);
        var fresh = Player(env, "fresh", age: 2);

        Assert.Equal(ServiceError.AccountTooNew, (await env.Ratings.SetAsync(fresh, "a.mod", 5)).Error);
        Assert.Equal(ServiceError.AccountTooNew, (await env.Comments.CreateAsync(fresh, "a.mod", "hi")).Error);
    }

    [Fact]
    public async Task Comment_ReplyDepthIsLimitedToOne()
    {
        using var env = NewEnv();
        var user = Player(env, "u");
        var top = await env.Comments.CreateAsync(user, "a.mod", "top");
        var reply = await env.Comments.CreateAsync(user, "a.mod", "reply", top.Value!.Id);
        var nested = await env.Comments.CreateAsync(user, "a.mod", "nested", reply.Value!.Id);

        Assert.True(reply.IsSuccess);
        Assert.Equal(ServiceError.Invalid, nested.Error);
        var list = await env.Comments.ListAsync("a.mod", null);
        Assert.Single(Assert.Single(list).Replies);
    }

    [Fact]
    public async Task Comment_ModAuthorCanHideAndPin_PlayerCannot()
    {
        using var env = NewEnv();
        var player = Player(env, "player");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", false, false);
        var comment = await env.Comments.CreateAsync(player, "a.mod", "hello");
        var id = comment.Value!.Id;

        Assert.Equal(ServiceError.Forbidden, (await env.Comments.SetHiddenAsync(player, id, true)).Error);

        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", true, false);
        var dev = env.AddUser("dev");
        Assert.True((await env.Comments.SetPinnedAsync(dev, id, true)).IsSuccess);
        Assert.True((await env.Comments.SetHiddenAsync(dev, id, true)).IsSuccess);

        using var db = env.CreateDbContext();
        Assert.Equal(0, (await db.Snapshots.SingleAsync()).CommentCount);
        Assert.Empty(await env.Comments.ListAsync("a.mod", null));
    }

    [Fact]
    public async Task Comment_CountAndSoftDeleteAreTracked()
    {
        using var env = NewEnv();
        var user = Player(env, "u");
        var comment = await env.Comments.CreateAsync(user, "a.mod", "x");

        using (var db = env.CreateDbContext())
        {
            Assert.Equal(1, (await db.Snapshots.SingleAsync()).CommentCount);
        }

        await env.Comments.DeleteOwnAsync(user, comment.Value!.Id);

        using var db2 = env.CreateDbContext();
        Assert.Equal(0, (await db2.Snapshots.SingleAsync()).CommentCount);
        Assert.Equal(1, await db2.Comments.CountAsync());
    }

    [Fact]
    public async Task BannedUser_CannotComment()
    {
        using var env = NewEnv();
        var banned = env.AddUser("troll", banned: true);

        Assert.Equal(ServiceError.Banned, (await env.Comments.CreateAsync(banned, "a.mod", "x")).Error);
    }
}
