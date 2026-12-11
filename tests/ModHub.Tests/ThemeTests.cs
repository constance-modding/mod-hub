using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModHub.Web.Options;
using ModHub.Web.Theme;
using SkiaSharp;

namespace ModHub.Tests;

public class ThemeTests
{
    private static readonly ThemeCssInput Themed = new(
        "abc123", true, true, true,
        new ThemeFrame(100, 90, 80, 70, 0.2),
        new ThemeFrame(85, 85, 85, 85, 0.2),
        null, true, true);

    [Fact]
    public void Css_Themed_UsesBorderImageSlicesAndAssets()
    {
        var css = ThemeCss.Build(Themed);

        Assert.Contains("border-image: url(\"/theme/card-frame.png?v=abc123\") 85 85 85 85 fill / 17px 17px 17px 17px stretch;", css);
        Assert.Contains("90 80 70 100 fill", css);
        Assert.Contains("@font-face { font-family: \"Constance Title\"", css);
        Assert.Contains("/theme/background.webp?v=abc123", css);
        Assert.Contains("--primary: #7B5289;", css);
    }

    [Fact]
    public void Css_Fallback_HasNoImageReferences()
    {
        var css = ThemeCss.Build(new ThemeCssInput("0", false, false, false, null, null, null, false, false));

        Assert.DoesNotContain("url(", css);
        Assert.Contains(".c-panel", css);
        Assert.Contains(".c-card", css);
        Assert.Contains(".btn-primary:hover", css);
    }

    [Fact]
    public void SiteTheme_MissingDirectory_FallsBack()
    {
        var theme = Create(Path.Combine(Path.GetTempPath(), "no-theme-" + Guid.NewGuid().ToString("N")));

        Assert.False(theme.IsAvailable);
        Assert.False(theme.HasLogo);
        Assert.DoesNotContain("url(", theme.Css);
        Assert.Null(theme.Get("background.webp"));
    }

    [Fact]
    public void SiteTheme_LoadsMetadataAndServesDerivedAssets()
    {
        var directory = Path.Combine(Path.GetTempPath(), "theme-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "WindowBackground.png"), Png(64, 36));
            File.WriteAllBytes(Path.Combine(directory, "CardFrame.png"), Png(40, 40));
            File.WriteAllBytes(Path.Combine(directory, "PanelFrame.png"), Png(40, 40));
            File.WriteAllBytes(Path.Combine(directory, "PanelBackdrop.png"), Png(40, 40));
            File.WriteAllText(Path.Combine(directory, "metadata.json"), """
                {"Images":{
                  "WindowBackground":{"File":"WindowBackground.png","Width":64,"Height":36,"Left":0,"Bottom":0,"Right":0,"Top":0},
                  "CardFrame":{"File":"CardFrame.png","Width":40,"Height":40,"Left":10,"Bottom":10,"Right":10,"Top":10},
                  "PanelFrame":{"File":"PanelFrame.png","Width":40,"Height":40,"Left":12,"Bottom":12,"Right":12,"Top":12},
                  "PanelBackdrop":{"File":"PanelBackdrop.png","Width":40,"Height":40,"Left":12,"Bottom":12,"Right":12,"Top":12},
                  "Logo":{"File":"../escape.png","Width":10,"Height":10,"Left":0,"Bottom":0,"Right":0,"Top":0}},
                 "Fonts":{}}
                """);

            var theme = Create(directory);

            Assert.True(theme.IsAvailable);
            Assert.False(theme.HasLogo);
            Assert.Equal("image/webp", theme.Get("background.webp")!.ContentType);
            Assert.NotNull(theme.Get("card-frame.png"));
            Assert.NotNull(theme.Get("panel-backdrop.png"));
            Assert.Contains("/theme/background.webp?v=" + theme.Version, theme.Css);
            Assert.Contains("10 10 10 10 fill", theme.Css);
            Assert.Null(theme.Get("../metadata.json"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BrushImage_DropsStrayIslandsAndCropsToMainShape()
    {
        using var bitmap = new SKBitmap(100, 50);
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.Purple })
        {
            canvas.DrawRect(10, 5, 70, 30, paint);
            canvas.DrawRect(85, 40, 5, 5, paint);
        }

        using var source = SKImage.FromBitmap(bitmap);
        var cleaned = BrushImage.KeepLargestShape(source.Encode(SKEncodedImageFormat.Png, 100).ToArray());

        using var result = SKBitmap.Decode(cleaned);
        Assert.Equal(70, result.Width);
        Assert.Equal(30, result.Height);
        Assert.Equal(255, result.GetPixel(35, 15).Alpha);
    }

    private static SiteTheme Create(string directory) => new(
        new SitePaths(
            Options.Create(new SiteOptions { DataDirectory = Path.GetTempPath(), ThemeDirectory = directory }),
            new TestHostEnvironment()),
        NullLogger<SiteTheme>.Instance);

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(255, 255, 255, 255));
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private sealed class TestHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
