using ModHub.Web.Common;
using ModHub.Web.Options;
using SkiaSharp;
using System.Security.Cryptography;

namespace ModHub.Web.Media;

public sealed record StoredImage(string Hash, int Width, int Height);

public interface IImageStore
{
    Task<Result<StoredImage>> StoreAsync(Stream source, CancellationToken ct = default);

    void Delete(string hash);

    bool Exists(string hash);

    string? ResolveFile(string fileName);

    IEnumerable<string> EnumerateHashes();
}

public sealed class ImageStore(SitePaths paths) : IImageStore
{
    public const long MaxUploadBytes = 5 * 1024 * 1024;
    public const int MaxSourceDimension = 8192;
    public const long MaxSourcePixels = 24_000_000;
    public const int MaxLongSide = 1920;
    public const int ThumbLongSide = 480;
    private const int Quality = 85;

    private static readonly SemaphoreSlim DecodeGate = new(2, 2);

    public async Task<Result<StoredImage>> StoreAsync(Stream source, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxUploadBytes)
            {
                return Result<StoredImage>.Fail(ServiceError.Invalid, "Image is larger than 5 MB.");
            }
        }

        buffer.Position = 0;
        using var codec = SKCodec.Create(buffer);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Webp or SKEncodedImageFormat.Gif))
        {
            return Result<StoredImage>.Fail(ServiceError.Invalid, "Unsupported image format (PNG, JPEG, WebP or GIF).");
        }

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxSourceDimension || info.Height > MaxSourceDimension)
        {
            return Result<StoredImage>.Fail(ServiceError.Invalid, $"Image dimensions must be at most {MaxSourceDimension} px.");
        }

        if ((long)info.Width * info.Height > MaxSourcePixels)
        {
            return Result<StoredImage>.Fail(ServiceError.Invalid, $"Image must have at most {MaxSourcePixels / 1_000_000} megapixels.");
        }

        byte[]? mainBytes;
        byte[]? thumbBytes;
        int width;
        int height;
        await DecodeGate.WaitAsync(ct);
        try
        {
            using var decoded = SKBitmap.Decode(codec, new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            if (decoded is null)
            {
                return Result<StoredImage>.Fail(ServiceError.Invalid, "The image could not be decoded.");
            }

            using var main = ResizeToLongSide(decoded, MaxLongSide);
            using var thumb = ResizeToLongSide(decoded, ThumbLongSide);
            mainBytes = Encode(main);
            thumbBytes = Encode(thumb);
            width = main.Width;
            height = main.Height;
        }
        finally
        {
            DecodeGate.Release();
        }

        if (mainBytes is null || thumbBytes is null)
        {
            return Result<StoredImage>.Fail(ServiceError.Invalid, "The image could not be encoded.");
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(mainBytes));
        var directory = Path.Combine(paths.MediaDirectory, hash[..2]);
        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(Path.Combine(directory, hash + ".webp"), mainBytes, ct);
        await File.WriteAllBytesAsync(Path.Combine(directory, hash + "_thumb.webp"), thumbBytes, ct);
        return Result<StoredImage>.Ok(new StoredImage(hash, width, height));
    }

    public void Delete(string hash)
    {
        foreach (var name in new[] { hash + ".webp", hash + "_thumb.webp" })
        {
            var file = PathFor(name);
            if (file is not null && File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    public bool Exists(string hash) => PathFor(hash + ".webp") is { } file && File.Exists(file);

    public string? ResolveFile(string fileName)
    {
        var file = PathFor(fileName);
        return file is not null && File.Exists(file) ? file : null;
    }

    public IEnumerable<string> EnumerateHashes()
    {
        if (!Directory.Exists(paths.MediaDirectory))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(paths.MediaDirectory, "*.webp", SearchOption.AllDirectories))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!name.EndsWith("_thumb", StringComparison.Ordinal))
            {
                yield return name;
            }
        }
    }

    private string? PathFor(string fileName)
    {
        var stem = fileName.EndsWith("_thumb.webp", StringComparison.Ordinal)
            ? fileName[..^"_thumb.webp".Length]
            : fileName.EndsWith(".webp", StringComparison.Ordinal) ? fileName[..^".webp".Length] : null;
        if (stem is null || stem.Length != 64 || !stem.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
        {
            return null;
        }

        return Path.Combine(paths.MediaDirectory, stem[..2], fileName);
    }

    private static SKBitmap ResizeToLongSide(SKBitmap source, int maxLongSide)
    {
        var longSide = Math.Max(source.Width, source.Height);
        if (longSide <= maxLongSide)
        {
            return source.Copy();
        }

        var scale = (double)maxLongSide / longSide;
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        return source.Resize(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? source.Copy();
    }

    private static byte[]? Encode(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Webp, Quality);
        return data?.ToArray();
    }
}
