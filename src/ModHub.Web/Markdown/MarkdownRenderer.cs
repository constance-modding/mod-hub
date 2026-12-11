using AngleSharp.Dom;
using Ganss.Xss;
using Markdig;

namespace ModHub.Web.Markdown;

public interface IMarkdownRenderer
{
    string Render(string? markdown);
}

public sealed class MarkdownRenderer : IMarkdownRenderer
{
    private static readonly string[] AllowedTags =
    [
        "p", "br", "hr", "h1", "h2", "h3", "h4", "h5", "h6", "strong", "em", "b", "i", "del", "s", "code", "pre",
        "blockquote", "ul", "ol", "li", "a", "img", "table", "thead", "tbody", "tfoot", "tr", "th", "td", "span", "div", "sup", "sub",
    ];

    private readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    private readonly HtmlSanitizer _sanitizer = CreateSanitizer();

    public string Render(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var html = Markdig.Markdown.ToHtml(markdown, _pipeline);
        return _sanitizer.Sanitize(html);
    }

    private static HtmlSanitizer CreateSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        foreach (var tag in AllowedTags)
        {
            sanitizer.AllowedTags.Add(tag);
        }

        sanitizer.AllowedAttributes.Clear();
        foreach (var attribute in new[] { "href", "src", "alt", "title", "class", "colspan", "rowspan", "align", "width", "height" })
        {
            sanitizer.AllowedAttributes.Add(attribute);
        }

        sanitizer.AllowedClasses.Clear();
        foreach (var cssClass in new[] { "task-list-item", "contains-task-list", "footnotes", "footnote-ref", "footnote-back-ref" })
        {
            sanitizer.AllowedClasses.Add(cssClass);
        }

        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("https");
        sanitizer.AllowedSchemes.Add("http");
        sanitizer.AllowedSchemes.Add("mailto");
        sanitizer.AllowDataAttributes = false;

        sanitizer.PostProcessNode += (_, e) =>
        {
            if (e.Node is not IElement element)
            {
                return;
            }

            if (element.LocalName == "a")
            {
                element.SetAttribute("rel", "nofollow ugc noopener");
                element.SetAttribute("target", "_blank");
            }
            else if (element.LocalName == "img")
            {
                var src = element.GetAttribute("src");
                if (src is null || !src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    element.Remove();
                }
            }
        };

        return sanitizer;
    }
}
