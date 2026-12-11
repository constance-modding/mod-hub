namespace ModHub.Tests;

public class MarkdownTests
{
    private readonly ModHub.Web.Markdown.MarkdownRenderer _renderer = new();

    [Fact]
    public void ScriptAndEventHandlers_AreNeutralized()
    {
        var html = _renderer.Render("hello <script>alert(1)</script> <img src=\"https://x/y.png\" onerror=\"alert(1)\"> [x](javascript:alert(1))");

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Links_GetRelAndTarget()
    {
        var html = _renderer.Render("[site](https://example.com)");

        Assert.Contains("rel=\"nofollow ugc noopener\"", html);
        Assert.Contains("target=\"_blank\"", html);
    }

    [Fact]
    public void Images_AreHttpsOnly()
    {
        var html = _renderer.Render("![a](https://example.com/a.png) ![b](http://example.com/b.png)");

        Assert.Contains("https://example.com/a.png", html);
        Assert.DoesNotContain("http://example.com/b.png", html);
    }
}
