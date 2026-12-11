using System.Security.Cryptography;
using ModHub.Web.Options;
using SkiaSharp;

namespace ModHub.Web.Theme;

public sealed record ThemeAsset(byte[] Bytes, string ContentType, string ETag);

public sealed class SiteTheme
{
    private readonly Dictionary<string, ThemeAsset> _assets = new(StringComparer.Ordinal);

    public SiteTheme(SitePaths paths, ILogger<SiteTheme> logger)
    {
        Version = "0";
        try
        {
            Load(paths.ThemeDirectory, logger);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Theme directory {Directory} could not be loaded, using the fallback palette", paths.ThemeDirectory);
            _assets.Clear();
        }

        Css = ThemeCss.Build(BuildInput());
        CssETag = Etag(System.Text.Encoding.UTF8.GetBytes(Css));
    }

    public string Version { get; private set; }
    public string Css { get; }
    public string CssETag { get; }
    public bool IsAvailable => _assets.Count > 0;
    public bool HasLogo => _assets.ContainsKey("logo.webp");

    public ThemeAsset? Get(string name) => _assets.GetValueOrDefault(name);

    private ThemeCssInput BuildInput()
    {
        ThemeFrame? Frame(ThemeImageInfo? info, string asset, double scale) =>
            info is { HasSlices: true } && _assets.ContainsKey(asset)
                ? new ThemeFrame(info.Left, info.Top, info.Right, info.Bottom, scale)
                : null;

        return new ThemeCssInput(
            Version,
            _assets.ContainsKey("background.webp"),
            _assets.ContainsKey("title-font.ttf"),
            _assets.ContainsKey("body-font.ttf"),
            Frame(_panel, "panel-frame.png", 0.2),
            Frame(_card, "card-frame.png", 0.22),
            Frame(_dialog, "dialog.png", 0.2),
            _assets.ContainsKey("row.png") && _assets.ContainsKey("row-selected.png"),
            _assets.ContainsKey("btn-hover.png") && _assets.ContainsKey("btn-pressed.png"));
    }

    private ThemeImageInfo? _panel;
    private ThemeImageInfo? _card;
    private ThemeImageInfo? _dialog;

    private void Load(string directory, ILogger logger)
    {
        var metadataPath = Path.Combine(directory, "metadata.json");
        if (!File.Exists(metadataPath))
        {
            logger.LogInformation("No theme metadata in {Directory}, using the fallback palette", directory);
            return;
        }

        var metadata = ThemeMetadata.Parse(File.ReadAllText(metadataPath));
        if (metadata is null)
        {
            return;
        }

        byte[]? Read(ThemeImageInfo? info)
        {
            if (info is null || string.IsNullOrEmpty(info.File) || info.File != Path.GetFileName(info.File))
            {
                return null;
            }

            var path = Path.Combine(directory, info.File);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        ThemeImageInfo? Image(string role) => metadata.Images.GetValueOrDefault(role);

        if (Read(Image("WindowBackground")) is { } background)
        {
            Add("background.webp", Resize(background, 2560, SKEncodedImageFormat.Webp, 70), "image/webp");
        }

        if (Read(Image("Logo")) is { } logo)
        {
            Add("logo.webp", Resize(logo, 960, SKEncodedImageFormat.Webp, 92), "image/webp");
        }

        _card = Image("CardFrame");
        if (Read(_card) is { } card)
        {
            Add("card-frame.png", card, "image/png");
        }

        _panel = Image("PanelFrame");
        if (Read(_panel) is { } panelFrame && Read(Image("PanelBackdrop")) is { } panelBackdrop)
        {
            Add("panel-frame.png", Tint(panelFrame, "#8A7A8C"), "image/png");
            Add("panel-backdrop.png", Tint(panelBackdrop, "#E62B1C2D"), "image/png");
        }

        _dialog = Image("Dialog");
        if (Read(_dialog) is { } dialog)
        {
            Add("dialog.png", Tint(dialog, "#2B1C2D"), "image/png");
        }

        if (Read(Image("ListRowNormal")) is { } row && Read(Image("ListRowSelected")) is { } rowSelected)
        {
            Add("row.png", Tint(row, "#992B1C2D"), "image/png");
            Add("row-selected.png", Tint(rowSelected, "#CC7B5289"), "image/png");
        }

        if (Read(Image("ButtonPrimaryHover")) is { } hover && Read(Image("ButtonPrimaryPressed")) is { } pressed)
        {
            Add("btn-hover.png", BrushImage.KeepLargestShape(hover), "image/png");
            Add("btn-pressed.png", BrushImage.KeepLargestShape(pressed), "image/png");
        }

        foreach (var (role, asset) in new[] { ("TitleFont", "title-font.ttf"), ("BodyFont", "body-font.ttf") })
        {
            if (metadata.Fonts.GetValueOrDefault(role) is { } font
                && font.File == Path.GetFileName(font.File)
                && File.Exists(Path.Combine(directory, font.File)))
            {
                Add(asset, File.ReadAllBytes(Path.Combine(directory, font.File)), "font/ttf");
            }
        }

        var hash = SHA256.HashData(_assets.OrderBy(a => a.Key, StringComparer.Ordinal).SelectMany(a => System.Text.Encoding.UTF8.GetBytes(a.Value.ETag)).ToArray());
        Version = Convert.ToHexString(hash)[..10].ToLowerInvariant();
    }

    private void Add(string name, byte[] bytes, string contentType) =>
        _assets[name] = new ThemeAsset(bytes, contentType, Etag(bytes));

    private static string Etag(byte[] bytes) => "\"" + Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant() + "\"";

    private static byte[] Resize(byte[] source, int maxWidth, SKEncodedImageFormat format, int quality)
    {
        using var bitmap = SKBitmap.Decode(source) ?? throw new InvalidDataException("Image could not be decoded");
        var target = bitmap;
        SKBitmap? resized = null;
        if (bitmap.Width > maxWidth)
        {
            var height = (int)Math.Round(bitmap.Height * (maxWidth / (double)bitmap.Width));
            resized = bitmap.Resize(new SKImageInfo(maxWidth, height, bitmap.ColorType, bitmap.AlphaType), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            target = resized ?? bitmap;
        }

        using var image = SKImage.FromBitmap(target);
        using var data = image.Encode(format, quality);
        resized?.Dispose();
        return data.ToArray();
    }

    private static byte[] Tint(byte[] source, string argbOrRgb)
    {
        using var bitmap = SKBitmap.Decode(source) ?? throw new InvalidDataException("Image could not be decoded");
        using var output = new SKBitmap(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(output))
        using (var paint = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(SKColor.Parse(argbOrRgb), SKBlendMode.SrcIn) })
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(bitmap, 0, 0, paint);
        }

        using var image = SKImage.FromBitmap(output);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
