using ModHub.Web.GitHub;

namespace ModHub.Tests;

public class PermissionTests
{
    [Fact]
    public async Task PushPermission_CanEdit()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: true, Admin: false);
        var dev = env.AddUser("dev");

        Assert.True(await env.Permissions.CanEditAsync(dev, "a.mod"));
    }

    [Fact]
    public async Task ReadOnlyPermission_IsRefused()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: false, Admin: false);
        var player = env.AddUser("player");

        Assert.False(await env.Permissions.CanEditAsync(player, "a.mod"));
    }

    [Fact]
    public async Task Admin_CanEditWithoutGitHub()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        var admin = env.AddUser("boss", admin: true);

        Assert.True(await env.Permissions.CanEditAsync(admin, "a.mod"));
        Assert.Equal(0, env.GitHub.RepoCalls);
    }

    [Fact]
    public async Task BannedUser_IsRefusedEvenWithPush()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: true, Admin: true);
        var banned = env.AddUser("troll", banned: true);

        Assert.False(await env.Permissions.CanEditAsync(banned, "a.mod"));
    }

    [Fact]
    public async Task RepoPermission_IsCached()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", Push: true, Admin: false);
        var dev = env.AddUser("dev");

        await env.Permissions.CanEditAsync(dev, "a.mod");
        await env.Permissions.CanEditAsync(dev, "a.mod");

        Assert.Equal(1, env.GitHub.RepoCalls);
    }

    [Fact]
    public async Task EditableMods_IntersectsReposCaseInsensitively()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.AddMod("b.mod", "Org/Other");
        env.GitHub.Repos["org/repo"] = new GitHubRepoInfo("org/repo", Push: true, Admin: false);
        env.GitHub.Repos["org/other"] = new GitHubRepoInfo("org/other", Push: false, Admin: false);
        var dev = env.AddUser("dev");

        var editable = await env.Permissions.EditableModsAsync(dev);

        Assert.Equal("a.mod", Assert.Single(editable).ModId);
    }
}
