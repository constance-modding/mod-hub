using ModDb.Models;
using ModHub.Web.GitHub;

namespace ModHub.Tests;

public class MetaIndexTests
{
    [Fact]
    public async Task MetaJson_ContainsScreenshotsWithAbsoluteUrls()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.AddMod("b.mod", "Org/Other");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", true, false);
        var dev = env.AddUser("dev");
        var shot = await env.Media.AddScreenshotAsync(dev, "a.mod", new MemoryStream(TestImages.Png(640, 360)), "First");
        Assert.True(shot.IsSuccess, shot.Message);
        await env.Pages.UpdateAsync(dev, "a.mod", new ModHub.Web.Content.ModPageUpdate("Short", "# Hi", new ModHub.Web.Content.ModLinksView("https://example.com", null, null, null, null)));

        var snapshot = await env.Meta.GetIndexAsync();
        var parsed = ModDbJson.DeserializeModMetaIndex(snapshot.Json);

        var meta = Assert.Single(parsed.Mods).Value;
        Assert.Equal("a.mod", meta.Id);
        Assert.Equal("Short", meta.Summary);
        Assert.Equal("https://example.com", meta.Links.Website);
        Assert.Equal("https://hub.example.com/mods/a.mod", meta.PageUrl);
        var image = Assert.Single(meta.Screenshots);
        Assert.StartsWith("https://hub.example.com/media/", image.Url);
        Assert.EndsWith("_thumb.webp", image.ThumbUrl);
        Assert.Equal("First", image.Caption);
        Assert.Equal(640, image.Width);
        Assert.False(string.IsNullOrEmpty(snapshot.ETag));
    }

    [Fact]
    public async Task MetaIndex_IsInvalidatedOnWrite()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new GitHubRepoInfo("Org/Repo", true, false);
        var dev = env.AddUser("dev");
        var before = await env.Meta.GetIndexAsync();

        await env.Pages.UpdateAsync(dev, "a.mod", new ModHub.Web.Content.ModPageUpdate("Hello", null, new ModHub.Web.Content.ModLinksView(null, null, null, null, null)));
        var after = await env.Meta.GetIndexAsync();

        Assert.Empty(before.Index.Mods);
        Assert.NotEqual(before.ETag, after.ETag);
        Assert.Equal("Hello", after.Index.Mods["a.mod"].Summary);
    }
}
