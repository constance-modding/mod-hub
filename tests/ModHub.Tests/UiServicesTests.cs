using Microsoft.EntityFrameworkCore;
using ModHub.Web.Common;
using ModHub.Web.Community;
using ModHub.Web.Data.Entities;
using ModHub.Web.GitHub;

namespace ModHub.Tests;

public class UiServicesTests
{
    private static TestEnv NewEnv()
    {
        var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo", "Alpha");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: false, Admin: false);
        return env;
    }

    [Fact]
    public async Task Comment_ModAuthorBadge_OwnerEditorAndLastEditor()
    {
        using var env = NewEnv();
        var owner = env.AddUser("org") with { Token = "t" };
        var editor = env.AddUser("editor") with { Token = "t" };
        var last = env.AddUser("last") with { Token = "t" };
        var other = env.AddUser("other") with { Token = "t" };
        using (var db = env.CreateDbContext())
        {
            db.AuditEntries.Add(new AuditEntry { UserId = editor.Id, Action = "page.update", TargetKind = "Page", TargetId = "a.mod", CreatedAt = env.Time.Now });
            db.AuditEntries.Add(new AuditEntry { UserId = other.Id, Action = "report.create", TargetKind = "Page", TargetId = "a.mod", CreatedAt = env.Time.Now });
            db.Pages.Add(new ModPage { ModId = "a.mod", UpdatedAt = env.Time.Now, UpdatedByUserId = last.Id });
            await db.SaveChangesAsync();
        }

        foreach (var user in new[] { owner, editor, last, other })
        {
            Assert.True((await env.Comments.CreateAsync(user, "a.mod", "hello from " + user.Login)).IsSuccess);
        }

        var badges = (await env.Comments.ListAsync("a.mod", null)).ToDictionary(c => c.Login, c => c.IsModAuthor);

        Assert.True(badges["org"]);
        Assert.True(badges["editor"]);
        Assert.True(badges["last"]);
        Assert.False(badges["other"]);
    }

    [Fact]
    public async Task Activity_ListsOwnCommentsAndRatingsOnly()
    {
        using var env = NewEnv();
        var me = env.AddUser("me") with { Token = "t" };
        var you = env.AddUser("you") with { Token = "t" };
        var activity = new ActivityService(env);
        await env.Comments.CreateAsync(me, "a.mod", "mine");
        await env.Comments.CreateAsync(you, "a.mod", "yours");
        await env.Ratings.SetAsync(me, "a.mod", 4);
        await env.Ratings.SetAsync(you, "a.mod", 1);

        var mine = await activity.GetAsync(me);

        Assert.Equal("mine", Assert.Single(mine.Comments).BodyMarkdown);
        Assert.Equal("Alpha", mine.Comments[0].ModName);
        Assert.Equal(4, Assert.Single(mine.Ratings).Stars);
    }

    [Fact]
    public async Task Admin_ListPagesAndReportsExposeAuthors()
    {
        using var env = NewEnv();
        var admin = env.AddUser("boss", admin: true) with { Token = "t" };
        var author = env.AddUser("talker") with { Token = "t" };
        var reporter = env.AddUser("reporter") with { Token = "t" };
        var comment = (await env.Comments.CreateAsync(author, "a.mod", "bad words")).Value!;
        var reports = new ReportService(env, env.Guard, env.Limiter, env.Time);
        Assert.True((await reports.ReportCommentAsync(reporter, comment.Id, "abuse")).IsSuccess);
        var adminService = new AdminService(env, new NoSync(), env.Meta, env.Permissions, env.Time);

        var list = (await adminService.ListReportsAsync(admin, false)).Value!;
        var pages = (await adminService.ListPagesAsync(admin, "alp")).Value!;

        Assert.Equal(author.Id, Assert.Single(list).CommentAuthorId);
        Assert.Equal("talker", list[0].CommentAuthorLogin);
        Assert.Equal("Alpha", Assert.Single(pages).Name);
        Assert.Empty((await adminService.ListPagesAsync(admin, "zzz")).Value!);
        Assert.Equal(ServiceError.Forbidden, (await adminService.ListPagesAsync(author, null)).Error);
    }

    [Fact]
    public async Task Admin_StaleAdminClaimIsRejectedByDatabase()
    {
        using var env = NewEnv();
        var stale = env.AddUser("former") with { IsAdmin = true, Token = "t" };
        var adminService = new AdminService(env, new NoSync(), env.Meta, env.Permissions, env.Time);

        Assert.Equal(ServiceError.Forbidden, (await adminService.ListPagesAsync(stale, null)).Error);
    }

    [Fact]
    public async Task Report_RefusedOnHiddenPage()
    {
        using var env = NewEnv();
        var reporter = env.AddUser("reporter") with { Token = "t" };
        var comment = (await env.Comments.CreateAsync(reporter, "a.mod", "hello")).Value!;
        var reports = new ReportService(env, env.Guard, env.Limiter, env.Time);
        using (var db = env.CreateDbContext())
        {
            db.Snapshots.Single(s => s.Id == "a.mod").IsHiddenInDatabase = true;
            db.SaveChanges();
        }

        Assert.Equal(ServiceError.NotFound, (await reports.ReportPageAsync(reporter, "a.mod", "x")).Error);
        Assert.Equal(ServiceError.NotFound, (await reports.ReportCommentAsync(reporter, comment.Id, "x")).Error);
    }

    private sealed class NoSync : ModHub.Web.Sync.IDatabaseSyncService
    {
        public ModHub.Web.Sync.SyncStatus? LastStatus => null;

        public Task<ModHub.Web.Sync.SyncResult> SyncAsync(bool force = false, CancellationToken ct = default) =>
            Task.FromResult(new ModHub.Web.Sync.SyncResult(true, 0, 0, null));
    }
}
