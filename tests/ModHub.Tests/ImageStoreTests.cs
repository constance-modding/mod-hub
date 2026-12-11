using ModHub.Web.Common;
using SkiaSharp;

namespace ModHub.Tests;

public class ImageStoreTests
{
    [Fact]
    public async Task NonImageBytes_AreRejected()
    {
        using var env = new TestEnv();

        var result = await env.Store.StoreAsync(new MemoryStream("not an image at all"u8.ToArray()));

        Assert.Equal(ServiceError.Invalid, result.Error);
    }

    [Fact]
    public async Task LargePng_IsResizedAndThumbnailWritten()
    {
        using var env = new TestEnv();

        var result = await env.Store.StoreAsync(new MemoryStream(TestImages.Png(3000, 1500)));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(1920, result.Value!.Width);
        Assert.Equal(960, result.Value.Height);
        var main = env.Store.ResolveFile(result.Value.Hash + ".webp");
        var thumb = env.Store.ResolveFile(result.Value.Hash + "_thumb.webp");
        Assert.NotNull(main);
        Assert.NotNull(thumb);
        using var thumbBitmap = SKBitmap.Decode(thumb!);
        Assert.Equal(480, thumbBitmap.Width);
    }

    [Fact]
    public async Task OversizedUpload_IsRejected()
    {
        using var env = new TestEnv();

        var result = await env.Store.StoreAsync(new MemoryStream(new byte[6 * 1024 * 1024]));

        Assert.Equal(ServiceError.Invalid, result.Error);
    }

    [Fact]
    public async Task OrphanFiles_AreCleanedUp()
    {
        using var env = new TestEnv();
        env.AddMod("a.mod", "Org/Repo");
        env.GitHub.Repos["Org/Repo"] = new ModHub.Web.GitHub.GitHubRepoInfo("Org/Repo", true, false);
        var dev = env.AddUser("dev");
        var added = await env.Media.AddScreenshotAsync(dev, "a.mod", new MemoryStream(TestImages.Png(100, 100)), "cap");
        Assert.True(added.IsSuccess, added.Message);
        var hash = added.Value!.Hash;
        Assert.True(env.Store.Exists(hash));

        await env.Media.RemoveScreenshotAsync(dev, "a.mod", added.Value.Id);

        Assert.False(env.Store.Exists(hash));
    }
}
